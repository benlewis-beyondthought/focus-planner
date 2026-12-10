using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FocusPlanner
{
    /// <summary>Where the app and the Claude connector meet. Both are built with this file.</summary>
    public static class PipeName
    {
        public static string DefaultData { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusPlanner"); } }

        /// <summary>A name that belongs to one data folder, and so to one Windows user.</summary>
        public static string For(string dir)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(dir).TrimEnd('\\').ToLowerInvariant()));
                return "FocusPlanner-" + BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
