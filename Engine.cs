using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CursorStudio {
    // No persistent process or privileged installer. Each switch stages the whole set
    // at a fresh path before changing any of the current user's settings.
    internal sealed class Engine {
        const string Scheme = "樱桃光标";
        const string Root = @"Control Panel\Cursors";
        const string DefaultScheme = "Windows Aero";
        const string Format = "CherryCursor.V1";
        const string Marker = "theme.txt";
        const string Renderer = "MultiSize.1";
        static readonly string[] Roles = ("Arrow Help AppStarting Wait Crosshair IBeam NWPen No " +
            "SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person").Split(' ');
        static readonly string[] Fields = Roles.Concat(new[] { Scheme, "CursorBaseSize", "Scheme Source", "" }).ToArray();
        static readonly object Gate = new object();
        static readonly Dictionary<string, Dictionary<string, Slot>> Trials =
            new Dictionary<string, Dictionary<string, Slot>>(StringComparer.OrdinalIgnoreCase);
        readonly string folder, pathBase, backup, prefix;
        readonly Dictionary<string, Slot> trial;

        sealed class Slot {
            public readonly RegistryValueKind Type;
            public readonly object Value;
            public Slot(object value, RegistryValueKind type) { Value = value; Type = type; }
            public static Slot Text(string s) { return new Slot(s, RegistryValueKind.String); }
            public static Slot Expand(string s) { return new Slot(s, RegistryValueKind.ExpandString); }
            public static Slot Number(int n) { return new Slot(n, RegistryValueKind.DWord); }
        }

        [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
        static extern bool SystemParametersInfoW(uint action, uint param, IntPtr value, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        static extern IntPtr LoadImageW(IntPtr instance, string file, uint type, int x, int y, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)]
        static extern bool DestroyCursor(IntPtr cursor);

        public Engine(string folder, bool sandbox) {
            if (String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder))
                throw new ArgumentException("请指定完整的本地光标目录。");
            this.folder = Path.GetFullPath(folder).TrimEnd('\\');
            if (this.folder.StartsWith(@"\\") || this.folder.Length < 4)
                throw new ArgumentException("请使用独立的本地光标目录。");
            pathBase = this.folder;
            if (pathBase.IndexOfAny(new char[] { ',', '%' }) >= 0) {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "\\";
                if (pathBase.StartsWith(local, StringComparison.OrdinalIgnoreCase))
                    pathBase = @"%LOCALAPPDATA%\" + pathBase.Substring(local.Length);
                if (pathBase.Contains(",") || !Same(Environment.ExpandEnvironmentVariables(pathBase), this.folder))
                    throw new IOException("光标目录不适合保存 Windows 指针方案。");
            }
            prefix = sandbox ? "test-" : "set-";
            backup = Path.Combine(this.folder, sandbox ? "trial.dat" : "before-v1.dat");
            if (sandbox) lock (Gate) {
                if (!Trials.TryGetValue(this.folder, out trial)) {
                    trial = Defaults(null);
                    Trials.Add(this.folder, trial);
                }
            }
        }

        static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static string Key(string field) { return field == Scheme ? Root + @"\Schemes" : Root; }
        Slot Get(string field) {
            if (trial != null) { Slot v; trial.TryGetValue(field, out v); return v; }
            using (var key = Registry.CurrentUser.OpenSubKey(Key(field), false)) {
                if (key == null) return null;
                object v = key.GetValue(field, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return null;
                var kind = key.GetValueKind(field);
                if (kind != RegistryValueKind.DWord && kind != RegistryValueKind.String && kind != RegistryValueKind.ExpandString)
                    throw new InvalidDataException("无法保留原有的光标设置格式。");
                return new Slot(v, kind);
            }
        }
        void Put(string field, Slot value) {
            if (trial != null) { trial[field] = value; return; }
            using (var key = value == null ? Registry.CurrentUser.OpenSubKey(Key(field), true)
                                           : Registry.CurrentUser.CreateSubKey(Key(field))) {
                if (value != null) key.SetValue(field, value.Value, value.Type);
                else if (key != null) key.DeleteValue(field, false);
            }
        }
        static int SizeOf(Slot v) {
            if (v != null && v.Value is int) {
                int n = (int)v.Value;
                if (n >= 16 && n <= 256) return n;
            }
            return 32;
        }
        void Set(Dictionary<string, Slot> values) {
            foreach (string field in Fields) Put(field, values[field]);
            if (trial != null) return;
            // Some Windows versions cache the base size separately. The optional
            // live size notification is undocumented. Persist CursorBaseSize above
            // and always use the documented SPI_SETCURSORS reload as well.
            SystemParametersInfoW(0x2029, 0, new IntPtr(SizeOf(values["CursorBaseSize"])), 0);
            if (!SystemParametersInfoW(0x0057, 0, IntPtr.Zero, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows 未能刷新指针。");
        }

        static Dictionary<string, Slot> Defaults(Slot oldScheme) {
            // Empty slots are Windows' built-in crosshair and I-beam.
            var names = ("arrow.cur helpsel.cur working.ani busy.ani - - pen.cur unavail.cur " +
                         "ns.cur ew.cur nwse.cur nesw.cur move.cur up.cur link.cur pin.cur person.cur").Split(' ');
            var values = new Dictionary<string, Slot>();
            for (int i = 0; i < Roles.Length; ++i) {
                string path = names[i] == "-" ? "" : @"%SystemRoot%\cursors\aero_" + names[i];
                values[Roles[i]] = Slot.Expand(path);
            }
            values[Scheme] = oldScheme;
            values["CursorBaseSize"] = Slot.Number(32);
            values["Scheme Source"] = Slot.Number(2);
            values[""] = Slot.Text(DefaultScheme);
            return values;
        }

        public bool HasBackup { get { return File.Exists(backup); } }
        public int CurrentSize { get { lock (Gate) return SizeOf(Get("CursorBaseSize")); } }
        static bool ValidId(string id) {
            return !String.IsNullOrEmpty(id) && id.Length <= 100 &&
                id.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                            (c >= '0' && c <= '9') || c == '-' || c == '_');
        }
        bool Owned(string dir) {
            string leaf = Path.GetFileName(dir);
            Guid ignored;
            return Same(Path.GetDirectoryName(dir), folder) && leaf.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(leaf.Substring(prefix.Length), "N", out ignored) &&
                (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0;
        }
        public string CurrentId { get { bool legacy; return CurrentTheme(out legacy); } }
        internal string CurrentTheme(out bool legacy) {
            legacy=false;
            lock (Gate) {
                Slot name = Get(""), entry = Get(Scheme);
                if (name == null || !Same(name.Value as string, Scheme) || entry == null ||
                    !(entry.Value is string)) return null;
                string[] paths = ((string)entry.Value).Split(',');
                if (paths.Length != Roles.Length) return null;
                string dir = null;
                for (int i = 0; i < paths.Length; ++i) {
                    Slot active = Get(Roles[i]);
                    if (active == null || !Same(active.Value as string, paths[i])) return null;
                    if (paths[i].StartsWith(pathBase + "\\", StringComparison.OrdinalIgnoreCase))
                        dir = Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(paths[i]));
                }
                if (dir == null || !Directory.Exists(dir) || !Owned(dir)) return null;
                string file = Path.Combine(dir, Marker);
                if (!File.Exists(file)) return null;
                var lines = File.ReadAllLines(file);
                if(lines.Length<2 || lines[0]!=Format || !ValidId(lines[1]))return null;
                legacy=lines.Length<4 || lines[3]!=Renderer;
                return lines[1];
            }
        }

        // An edited theme and the version Windows still has may share the same ID.
        internal bool Matches(byte[][] encoded) {
            if(CurrentId==null || encoded.Length!=Roles.Length)return false;
            for(int i=0;i<Roles.Length;i++) {
                var v=Get(Roles[i]);
                var file=v==null ? null : v.Value as string;
                bool custom=file!=null && file.StartsWith(pathBase+"\\",StringComparison.OrdinalIgnoreCase);
                if(!custom) { if(encoded[i]!=null)return false; continue; }
                if(encoded[i]==null)return false;
                string p=Environment.ExpandEnvironmentVariables(file);
                if(!Owned(Path.GetDirectoryName(p)) || !File.Exists(p) ||
                   new FileInfo(p).Length!=encoded[i].Length || !File.ReadAllBytes(p).SequenceEqual(encoded[i]))return false;
            }
            return true;
        }
        // A length-limited, checked snapshot preserves raw %variables%, missing
        // entries, value types and the user's preexisting identically named scheme.
        void SaveBackup(Dictionary<string, Slot> values) {
            string temp = backup + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
            using (var mem = new MemoryStream())
            using (var w = new BinaryWriter(mem, Encoding.UTF8)) {
                w.Write(Format);
                foreach (string field in Fields) {
                    Slot v = values[field];
                    w.Write(field);
                    w.Write(v == null ? 0 : (int)v.Type);
                    if (v == null) continue;
                    if (v.Type == RegistryValueKind.DWord) w.Write((int)v.Value);
                    else w.Write((string)v.Value);
                }
                w.Flush();
                if (mem.Length > 1024 * 1024) throw new IOException("原有光标设置过大。");
                using (var sha = SHA256.Create()) w.Write(sha.ComputeHash(mem.ToArray()));
                w.Flush();
                using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    mem.WriteTo(f);
                    f.Flush(true);
                }
                File.Move(temp, backup);
            }
        }
        Dictionary<string, Slot> ReadBackup() {
            var info = new FileInfo(backup);
            if (!info.Exists) throw new IOException("没有找到原光标备份。");
            const string damaged = "原光标备份不完整。已停止更改。";
            if (info.Length < 32 || info.Length > 1024 * 1024 + 32 ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(damaged);
            byte[] bytes = File.ReadAllBytes(backup);
            using (var sha = SHA256.Create())
                if (!sha.ComputeHash(bytes, 0, bytes.Length - 32).SequenceEqual(bytes.Skip(bytes.Length - 32)))
                    throw new InvalidDataException(damaged);
            var values = new Dictionary<string, Slot>();
            using (var r = new BinaryReader(new MemoryStream(bytes, 0, bytes.Length - 32, false), Encoding.UTF8)) {
                if (r.ReadString() != Format) throw new InvalidDataException(damaged);
                foreach (string field in Fields) {
                    if (r.ReadString() != field) throw new InvalidDataException(damaged);
                    var kind = (RegistryValueKind)r.ReadInt32();
                    if ((int)kind == 0) values[field] = null;
                    else if (kind == RegistryValueKind.DWord) values[field] = Slot.Number(r.ReadInt32());
                    else if (kind == RegistryValueKind.String || kind == RegistryValueKind.ExpandString)
                        values[field] = new Slot(r.ReadString(), kind);
                    else throw new InvalidDataException(damaged);
                }
                if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException(damaged);
            }
            return values;
        }

        static string Extension(byte[] bytes) {
            const string bad = "指针数据损坏或格式不受支持。";
            if (bytes.Length < 22) throw new InvalidDataException(bad);
            if (BitConverter.ToUInt32(bytes, 0) == 0x46464952) {
                if (BitConverter.ToUInt32(bytes, 8) != 0x4e4f4341 ||
                    BitConverter.ToUInt32(bytes, 4) != bytes.Length - 8) throw new InvalidDataException(bad);
                return ".ani";
            }
            int count = BitConverter.ToUInt16(bytes, 4);
            if (BitConverter.ToUInt32(bytes, 0) != 0x20000 || count == 0 || 6 + 16 * count > bytes.Length)
                throw new InvalidDataException(bad);
            for (int p = 6; p < 6 + count * 16; p += 16) {
                long offset = BitConverter.ToUInt32(bytes, p + 12), length = BitConverter.ToUInt32(bytes, p + 8);
                if (offset < 6 + count * 16 || length < 16 || offset + length > bytes.Length ||
                    BitConverter.ToUInt16(bytes, p + 4) >= (bytes[p] == 0 ? 256 : bytes[p]) ||
                    BitConverter.ToUInt16(bytes, p + 6) >= (bytes[p+1] == 0 ? 256 : bytes[p+1]))
                    throw new InvalidDataException(bad);
            }
            return ".cur";
        }

        Dictionary<string, Slot> Stage(string dir, string id, string name, int size, byte[][] files) {
            var result = Defaults(null);
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, Marker), new[] { Format, id, name, Renderer }, Encoding.UTF8);
            for (int i = 0; i < files.Length; ++i) {
                if (files[i] == null) continue;
                string file = Roles[i] + Extension(files[i]);
                string path = Path.Combine(dir, file);
                File.WriteAllBytes(path, files[i]);
                // Native decoder test without setting or sharing a system cursor.
                IntPtr handle = LoadImageW(IntPtr.Zero, path, 2, size, size, 0x10);
                if (handle == IntPtr.Zero)
                    throw new InvalidDataException("Windows 无法读取指针 " + file + "。");
                DestroyCursor(handle);
                result[Roles[i]] = Slot.Expand(Path.Combine(pathBase, Path.GetFileName(dir), file));
            }
            result[Scheme] = Slot.Expand(String.Join(",", Roles.Select(r => (string)result[r].Value)));
            result["CursorBaseSize"] = Slot.Number(size);
            result["Scheme Source"] = Slot.Number(1);
            result[""] = Slot.Text(Scheme);
            return result;
        }

        // Only known files under a directly owned GUID folder can be retired.
        // A locked file can be collected again at the next successful switch.
        void Cleanup(params Dictionary<string, Slot>[] keep) {
            try {
                var protectedPaths = keep.SelectMany(k => k.Values)
                    .Where(v => v != null && v.Value is string).Select(v => (string)v.Value).ToList();
                if (trial == null) {
                    using (var key = Registry.CurrentUser.OpenSubKey(Key(Scheme), false))
                        if (key != null) foreach (string name in key.GetValueNames()) {
                            string s = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                            if (s != null) protectedPaths.Add(s);
                        }
                }
                foreach (var dir in Directory.GetDirectories(folder, prefix + "*")) {
                    try {
                        if (!Owned(dir) || protectedPaths.Any(s =>
                            s.IndexOf(Path.GetFileName(dir), StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                        string marker = Path.Combine(dir, Marker);
                        if (!File.Exists(marker) || File.ReadLines(marker).FirstOrDefault() != Format) continue;
                        foreach (var role in Roles) {
                            File.Delete(Path.Combine(dir, role + ".cur"));
                            File.Delete(Path.Combine(dir, role + ".ani"));
                        }
                        File.Delete(marker);
                        Directory.Delete(dir, false);
                    } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        enum Mode { Apply, Restore, Reset }
        void Change(Mode mode, string id, string name, int size, byte[][] files) {
            lock (Gate) {
                Directory.CreateDirectory(folder);
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("请使用本地光标目录。");
                using (var lease = new FileStream(Path.Combine(folder, prefix + "switch.lock"),
                                                  FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
                    var before = Fields.ToDictionary(f => f, Get);
                    bool existing = HasBackup;
                    var original = existing || mode == Mode.Restore ? ReadBackup() : before;
                    var desired = before;
                    bool rollbackFailed = false;
                    try {
                        if (mode == Mode.Restore) desired = original;
                        else if (mode == Mode.Reset) desired = Defaults(original[Scheme]);
                        else desired = Stage(Path.Combine(folder, prefix + Guid.NewGuid().ToString("N")),
                                             id, name, size, files);
                        if (!existing) { SaveBackup(before); ReadBackup(); }
                        try {
                            Set(desired);
                            if (mode == Mode.Restore) File.Delete(backup);
                        } catch (Exception e) {
                            try { Set(before); }
                            catch (Exception) {
                                rollbackFailed = true;
                                throw new IOException("切换未完成，请保留原方案备份并重试恢复。", e);
                            }
                            throw new IOException("已撤销本次更改。" + e.Message, e);
                        }
                    } catch {
                        if (!rollbackFailed) Cleanup(before, original);
                        throw;
                    }
                    Cleanup(desired, original);
                }
            }
        }

        public void Apply(string id, string name, int size, byte[][] files) {
            if (!ValidId(id) || String.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(Char.IsControl))
                throw new ArgumentException("光标主题名称或编号无效。");
            if (size < 24 || size > 128) throw new ArgumentOutOfRangeException("size", "请选择 24 至 128 像素。");
            if (files == null || files.Length != Roles.Length || files.All(f => f == null))
                throw new ArgumentException("光标主题需要 17 个位置，至少包含一项可用指针。");
            if (files.Sum(f => f == null ? 0L : f.LongLength) > 256L * 1024 * 1024)
                throw new InvalidDataException("指针文件总量过大。");
            foreach (var bytes in files) if (bytes != null) Extension(bytes);
            Change(Mode.Apply, id, name, size, files);
        }
        public void Restore() { Change(Mode.Restore, null, null, 0, null); }
        public void Reset() { Change(Mode.Reset, null, null, 0, null); }
    }
}
