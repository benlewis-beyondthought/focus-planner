using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace FocusPlanner
{
    /// <summary>Answers one line of JSON per connection. Only this Windows user, on this computer, can connect.</summary>
    public class PipeServer
    {
        const int MaxLine = 512 * 1024, Wait = 5000;
        readonly string name;
        readonly Func<string, string> answer;
        readonly Action<string> log;

        public PipeServer(string name, Func<string, string> answer, Action<string> log) { this.name = name; this.answer = answer; this.log = log; }

        public void Start()
        {
            for (int i = 0; i < 2; i++) new Thread(Loop) { IsBackground = true, Name = "pipe" }.Start();
        }

        NamedPipeServerStream Open()
        {
            var me = WindowsIdentity.GetCurrent().User;
            var rules = new PipeSecurity();
            rules.SetOwner(me);
            rules.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            rules.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(name, PipeDirection.InOut, 2, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, rules);
        }

        void Loop()
        {
            int misses = 0;
            while (true)
            {
                try
                {
                    using (var pipe = Open())
                    {
                        pipe.WaitForConnection();
                        misses = 0;
                        // A client that connects and then says nothing must not hold the pipe.
                        using (new Timer(delegate { try { pipe.Dispose(); } catch { } }, null, Wait, Timeout.Infinite))
                        {
                            string line = ReadLine(pipe);
                            if (line == null) continue;
                            var reply = Encoding.UTF8.GetBytes(answer(line) + "\n");
                            pipe.Write(reply, 0, reply.Length);
                            pipe.WaitForPipeDrain();
                        }
                    }
                }
                catch (ObjectDisposedException) { }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    if (ex is IOException && misses == 0) { misses++; continue; }
                    if (++misses <= 3) log("pipe: " + ex.Message);
                    Thread.Sleep(Math.Min(10000, 200 * misses));
                }
            }
        }

        static string ReadLine(Stream s)
        {
            var all = new MemoryStream();
            var buf = new byte[4096];
            while (all.Length < MaxLine)
            {
                int n = s.Read(buf, 0, buf.Length);
                if (n <= 0) return null;
                int end = Array.IndexOf(buf, (byte)'\n', 0, n);
                all.Write(buf, 0, end >= 0 ? end : n);
                if (end >= 0) return Encoding.UTF8.GetString(all.ToArray());
            }
            return null;
        }
    }
}
