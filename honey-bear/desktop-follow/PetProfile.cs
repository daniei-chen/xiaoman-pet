using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HoneyBearFollower
{
    internal sealed class PetState
    {
        internal string Variant;
        internal int X, Y, DisplayX, DisplayY, Width;

        internal bool SameLocation(PetState other)
        {
            return Variant == other.Variant && X == other.X && Y == other.Y &&
                DisplayX == other.DisplayX && DisplayY == other.DisplayY && Width == other.Width;
        }
    }

    internal sealed class PetProfile
    {
        private static readonly Regex selected = new Regex(@"(?m)^[ \t]*selected-avatar-id[ \t]*=[ \t]*""([^""]+)""");
        private static readonly Regex visible = new Regex(@"(?m)^[ \t]*avatar-overlay-pet-visible[ \t]*=[ \t]*false\b");
        private static readonly Regex width = new Regex(@"(?m)^[ \t]*avatar-overlay-mascot-width-px[ \t]*=[ \t]*(\d+)");
        private readonly string directory;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private PetState previous;

        internal PetProfile()
        {
            directory = Environment.GetEnvironmentVariable("CODEX_HOME");
            string pathFile = Path.Combine(Program.Directory, "profile-path.txt");
            if (File.Exists(pathFile))
            {
                string configured = File.ReadAllText(pathFile).Trim();
                if (File.Exists(Path.Combine(configured, "config.toml"))) directory = configured;
            }
            if (string.IsNullOrEmpty(directory))
            {
                directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            }
        }

        internal PetState Read()
        {
            try
            {
                string config;
                using (var stream = new FileStream(Path.Combine(directory, "config.toml"),
                    FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    config = reader.ReadToEnd();
                }

                Match pet = selected.Match(config);
                if (!pet.Success || visible.IsMatch(config)) return previous = null;
                string id = pet.Groups[1].Value;
                string variant;
                switch (id)
                {
                    case "pet_6b26bea12fc881919f00554ea1abdf6d":
                    case "custom:xiaohuangtun-snow":
                    case "custom:xiaoman":
                        variant = "winter";
                        break;
                    case "pet_6b26be9a22888191848e049db720047b":
                    case "custom:xiaohuangtun":
                        variant = "classic";
                        break;
                    default:
                        return previous = null;
                }

                Match size = width.Match(config);
                int mascotWidth = size.Success ? int.Parse(size.Groups[1].Value) : 143;
                if (mascotWidth < 36 || mascotWidth > 512) return previous = null;

                string layout = QueryBounds(Path.Combine(directory, ".codex-global-state.sqlite"));
                if (layout == null) return previous != null && previous.Variant == variant ? previous : null;
                var bounds = serializer.Deserialize<Dictionary<string, object>>(layout);
                var display = (Dictionary<string, object>)bounds["displayBounds"];
                return previous = new PetState
                {
                    Variant = variant,
                    X = Convert.ToInt32(bounds["x"]),
                    Y = Convert.ToInt32(bounds["y"]),
                    DisplayX = Convert.ToInt32(display["x"]),
                    DisplayY = Convert.ToInt32(display["y"]),
                    Width = mascotWidth
                };
            }
            catch (IOException) { return previous; }
            catch (ArgumentException) { return previous; }
            catch (KeyNotFoundException) { return previous; }
        }

        private static string QueryBounds(string file)
        {
            const string query = "SELECT value FROM settings WHERE key='electron-avatar-overlay-bounds' LIMIT 1";
            IntPtr database;
            int result = sqlite3_open_v2(Utf8(file), out database, 1, IntPtr.Zero);
            try
            {
                if (result != 0) return null;
                IntPtr statement;
                if (sqlite3_prepare_v2(database, Utf8(query), -1, out statement, IntPtr.Zero) != 0) return null;
                try
                {
                    if (sqlite3_step(statement) != 100) return null;
                    IntPtr value = sqlite3_column_text(statement, 0);
                    int bytes = sqlite3_column_bytes(statement, 0);
                    if (value == IntPtr.Zero || bytes == 0) return null;
                    var buffer = new byte[bytes];
                    Marshal.Copy(value, buffer, 0, bytes);
                    return Encoding.UTF8.GetString(buffer);
                }
                finally { sqlite3_finalize(statement); }
            }
            finally { if (database != IntPtr.Zero) sqlite3_close(database); }
        }

        private static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value + '\0'); }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr database, int flags, IntPtr virtualFileSystem);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr database, byte[] sql, int count, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr database);
    }
}
