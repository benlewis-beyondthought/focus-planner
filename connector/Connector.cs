using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("Focus connector")]
[assembly: AssemblyDescription("Connects Claude to the Focus app on this computer")]

namespace FocusPlanner
{
    using Map = Dictionary<string, object>;

    /// <summary>
    /// A local MCP server: Claude starts it, and it passes each tool call to the running Focus app.
    /// It opens no network connection and keeps no data. tools.json says what Claude can do.
    /// </summary>
    public static class Connector
    {
        const string Instructions = "Focus is the user's time-blocking app on this computer. Before planning a day or a week, load this plugin's \"plan\" skill; before reviewing one, its \"review\" skill. Propose first: call save_plan only after the user approves the plan.";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 };
        static string data;

        public static int Main(string[] args)
        {
            data = args.Length == 2 && args[0] == "--data" ? args[1] : null;
            var utf8 = new UTF8Encoding(false);
            var input = new StreamReader(Console.OpenStandardInput(), utf8);
            var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { NewLine = "\n", AutoFlush = true };
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (line.Trim() == "") continue;
                string reply = Handle(line);
                if (reply != null) output.WriteLine(reply);
            }
            return 0;
        }

        static string Handle(string line)
        {
            object id = null;
            try
            {
                Map m;
                try { m = Json.DeserializeObject(line) as Map; } catch { m = null; }
                if (m == null) return Error(null, -32700, "The message was not readable.");
                bool asks = m.TryGetValue("id", out id);
                string method = Get(m, "method") as string;
                var p = Get(m, "params") as Map ?? new Map();
                if (!asks || method == null) return null;   // A notification, or a reply to something we never sent.
                switch (method)
                {
                    case "initialize":
                        return Result(id, new Map
                        {
                            { "protocolVersion", Version(Get(p, "protocolVersion") as string) }, { "capabilities", new Map { { "tools", new Map() } } },
                            { "serverInfo", new Map { { "name", "focus" }, { "title", "Focus" }, { "version", "1.3.0" } } }, { "instructions", Instructions }
                        });
                    case "ping": return Result(id, new Map());
                    case "tools/list": return Result(id, new Map { { "tools", Json.DeserializeObject(Resource("tools.json")) } });
                    case "tools/call": return Result(id, Call(Get(p, "name") as string, Get(p, "arguments") ?? new Map()));
                }
                return Error(id, -32601, "Unknown method.");
            }
            catch (Exception x) { return Error(id, -32603, x.Message); }
        }

        /// <summary>The version the client asks for, if this server knows it.</summary>
        static string Version(string asked) { return asked == "2024-11-05" || asked == "2025-03-26" ? asked : "2025-06-18"; }

        static Map Call(string tool, object args)
        {
            string text;
            bool ok = false;
            try
            {
                var r = Json.DeserializeObject(Send(Json.Serialize(new Map { { "method", tool }, { "args", args } }))) as Map;
                ok = r != null && true.Equals(Get(r, "ok"));
                text = ok ? Json.Serialize(Get(r, "result")) : (r == null ? null : Get(r, "error") as string) ?? "Focus gave no answer.";
            }
            catch (Exception x) { text = x.Message; }
            return new Map { { "content", new[] { new Map { { "type", "text" }, { "text", text } } } }, { "isError", !ok } };
        }

        // ---- The app ----

        static string Send(string line)
        {
            string name = PipeName.For(data ?? PipeName.DefaultData);
            var pipe = Open(name, 500);
            if (pipe == null && data == null && Launch())
                for (int i = 0; i < 20 && pipe == null; i++) pipe = Open(name, 500);
            if (pipe == null) throw new Exception("The Focus app is not running. Ask the user to open Focus Planner from the Start menu, then try again.");
            using (pipe)
            {
                // The app made this pipe only if it belongs to the same Windows user.
                if (!WindowsIdentity.GetCurrent().User.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))) throw new Exception("Something other than the user's Focus app answered.");
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                pipe.Write(bytes, 0, bytes.Length);
                var read = Task.Run(() => new StreamReader(pipe, Encoding.UTF8).ReadLine());
                if (!read.Wait(15000) || read.Result == null) throw new Exception("Focus did not answer in time. Read the plan again before retrying, in case the change was saved.");
                return read.Result;
            }
        }

        static NamedPipeClientStream Open(string name, int wait)
        {
            var p = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
            try { p.Connect(wait); return p; }
            catch (TimeoutException) { p.Dispose(); return null; }
            catch (IOException) { p.Dispose(); Thread.Sleep(wait); return null; }
        }

        /// <summary>Opens the installed app the way a double-click does. As our own child it would share Claude's private copy of AppData, and so another plan.</summary>
        static bool Launch()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FocusPlanner", "FocusPlanner.exe");
            if (!File.Exists(exe)) throw new Exception("The Focus app is not installed on this computer.");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + exe + "\"") { UseShellExecute = false });
            return true;
        }

        // ---- JSON-RPC ----

        static object Get(Map m, string key) { object o; m.TryGetValue(key, out o); return o; }
        static string Result(object id, Map result) { return Json.Serialize(new Map { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } }); }
        static string Error(object id, int code, string message) { return Json.Serialize(new Map { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Map { { "code", code }, { "message", message } } } }); }

        static string Resource(string name)
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name), Encoding.UTF8)) return r.ReadToEnd();
        }
    }
}
