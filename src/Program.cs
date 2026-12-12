// WoW Settings Copier — копіювання налаштувань між персонажами World of Warcraft
// Збірка: .NET Framework 4.x WinForms (вбудований у Windows 10/11)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("WoW Settings Copier")]
[assembly: System.Reflection.AssemblyProduct("WoW Settings Copier")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

namespace WowSettingsCopier
{
    // ───────────────────────────── Модель ─────────────────────────────
    class Flavour
    {
        public string Folder;   // _retail_
        public string Dir;      // повний шлях до _retail_
        public string Title;
        public string Wtf { get { return Path.Combine(Dir, "WTF"); } }
        public override string ToString() { return Title; }
    }

    class CharInfo
    {
        public string Account, Realm, Name, Dir;
        public DateTime Modified;
        public int AddonFiles;
        public string AceKey { get { return Name + " - " + Realm; } }
        public string Id { get { return Account + "|" + Realm + "|" + Name; } }
        public string AccountDir { get { return Path.GetDirectoryName(Path.GetDirectoryName(Dir)); } }
    }

    class Category
    {
        public string Id, Title, Hint;
        public bool DefaultOn = true;
        public Func<string, bool> MatchFile;   // ім'я файлу у корені папки персонажа
        public string DirName;                 // або ім'я підпапки
    }

    // ───────────────────────────── Налаштування програми ─────────────────────────────
    static class AppSettings
    {
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WoWSettingsCopier"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Dictionary<string, string> Load()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> d)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, d.Select(kv => kv.Key + "=" + kv.Value), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ───────────────────────────── Робота з файлами WoW ─────────────────────────────
    static class Wow
    {
        public static readonly List<Category> Categories = new List<Category>
        {
            new Category { Id = "addons", Title = "Увімкнені аддони (список)",
                Hint = "AddOns.txt — які аддони увімкнені на персонажі.",
                MatchFile = f => f.Equals("AddOns.txt", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "sv", Title = "Налаштування аддонів персонажа",
                Hint = "Папка SavedVariables персонажа — усі per-character налаштування аддонів.",
                DirName = "SavedVariables" },
            new Category { Id = "profiles", Title = "Профілі аддонів Ace3 (ElvUI, Bartender4, Details!, Plater, DBM…)",
                Hint = "Багато аддонів зберігають, який профіль вибрано, у спільних файлах акаунта.\nЦільовому персонажу буде призначено той самий профіль, що й у джерела.\nПрацює, коли обидва персонажі на одному акаунті WoW." },
            new Category { Id = "bindings", Title = "Бінди клавіш",
                Hint = "bindings-cache.wtf та click-bindings-cache.txt — прив'язки клавіш і клік-касти персонажа.",
                MatchFile = f => f.StartsWith("bindings-cache", StringComparison.OrdinalIgnoreCase) ||
                               f.StartsWith("click-bindings-cache", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "macros", Title = "Макроси персонажа",
                Hint = "macros-cache.txt — макроси саме цього персонажа (спільні макроси акаунта і так однакові).",
                MatchFile = f => f.StartsWith("macros-cache", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "editmode", Title = "Edit Mode (розташування інтерфейсу)",
                Hint = "edit-mode-cache-*.txt — макети Edit Mode персонажа та який макет активний.",
                MatchFile = f => f.StartsWith("edit-mode-cache", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "cooldown", Title = "Cooldown Manager (менеджер відновлень)",
                Hint = "cooldownmanager.txt — макети Cooldown Manager. Вони прив'язані до спеціалізацій, тож мають сенс між персонажами одного класу.",
                MatchFile = f => f.StartsWith("cooldownmanager", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "config", Title = "Ігрові налаштування персонажа (CVars)",
                Hint = "config-cache.wtf — налаштування інтерфейсу та гри, що зберігаються для персонажа.",
                MatchFile = f => f.StartsWith("config-cache", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "chat", Title = "Чат (вкладки, канали, кольори)",
                Hint = "chat-cache.txt — вікна чату, вкладки, фільтри каналів і кольори.",
                MatchFile = f => f.StartsWith("chat-cache", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "layout", Title = "Положення вікон і фреймів",
                Hint = "layout-local.txt — збережені позиції перетягнутих фреймів.",
                MatchFile = f => f.StartsWith("layout-local", StringComparison.OrdinalIgnoreCase) },
            new Category { Id = "other", Title = "Усе інше в папці персонажа",
                Hint = "Усі інші файли й папки, яких немає у списку вище." },
            new Category { Id = "nosync", Title = "Вимкнути серверну синхронізацію налаштувань", DefaultOn = false,
                Hint = "Вмикай, ТІЛЬКИ якщо після входу в гру бінди/макроси/налаштування повертаються старі.\n" +
                       "Пише в Config.wtf: synchronizeSettings, synchronizeConfig, synchronizeBindings, synchronizeMacros = 0.\n" +
                       "Наслідок: налаштування перестануть синхронізуватися з сервером Blizzard між ПК." },
        };

        static readonly Dictionary<string, string> FlavourTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "_retail_", "Retail" }, { "_classic_", "Classic (MoP/Cata)" }, { "_classic_era_", "Classic Era" },
            { "_anniversary_", "Classic Anniversary" }, { "_ptr_", "PTR" }, { "_xptr_", "PTR 2" },
            { "_beta_", "Beta" }, { "_classic_ptr_", "Classic PTR" }, { "_classic_beta_", "Classic Beta" },
        };

        static bool IsFlavourDir(string d) { return Directory.Exists(Path.Combine(d, "WTF", "Account")); }

        static Flavour MakeFlavour(string dir)
        {
            string name = Path.GetFileName(dir.TrimEnd('\\', '/'));
            string title;
            if (!FlavourTitles.TryGetValue(name, out title)) title = name;
            return new Flavour { Folder = name, Dir = dir, Title = title };
        }

        /// Приймає будь-що: корінь WoW, _retail_, WTF.
        public static List<Flavour> FindFlavours(string picked)
        {
            var list = new List<Flavour>();
            if (string.IsNullOrWhiteSpace(picked) || !Directory.Exists(picked)) return list;
            string p = Path.GetFullPath(picked).TrimEnd('\\', '/');
            string leaf = Path.GetFileName(p);
            if (leaf.Equals("Account", StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);
            leaf = Path.GetFileName(p);
            if (leaf.Equals("WTF", StringComparison.OrdinalIgnoreCase)) p = Path.GetDirectoryName(p);

            string root = p;
            if (IsFlavourDir(p))
            {
                string parent = Path.GetDirectoryName(p);
                root = parent ?? p;
                list.Add(MakeFlavour(p));
            }
            try
            {
                foreach (var d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith("_") && n.EndsWith("_") && IsFlavourDir(d) &&
                        !list.Any(f => f.Dir.Equals(d, StringComparison.OrdinalIgnoreCase)))
                        list.Add(MakeFlavour(d));
                }
            }
            catch { }
            return list.OrderBy(f => f.Folder.Equals("_retail_", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                       .ThenBy(f => f.Title).ToList();
        }

        public static string AutoDetect()
        {
            var cands = new List<string>();
            foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
            {
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(key))
                    {
                        var v = k != null ? k.GetValue("InstallPath") as string : null;
                        if (!string.IsNullOrEmpty(v)) cands.Add(v);
                    }
                }
                catch { }
            }
            foreach (var drive in new[] { "C", "D", "E", "F" })
            {
                cands.Add(drive + @":\Program Files (x86)\World of Warcraft");
                cands.Add(drive + @":\Program Files\World of Warcraft");
                cands.Add(drive + @":\World of Warcraft");
                cands.Add(drive + @":\Games\World of Warcraft");
                cands.Add(drive + @":\Battle.net\World of Warcraft");
            }
            foreach (var c in cands)
            {
                try { if (FindFlavours(c).Count > 0) return c.TrimEnd('\\'); } catch { }
            }
            return null;
        }

        public static List<CharInfo> LoadCharacters(Flavour fl)
        {
            var res = new List<CharInfo>();
            string accRoot = Path.Combine(fl.Wtf, "Account");
            if (!Directory.Exists(accRoot)) return res;
            foreach (var acc in SafeDirs(accRoot))
            {
                foreach (var realm in SafeDirs(acc))
                {
                    string rn = Path.GetFileName(realm);
                    if (rn.Equals("SavedVariables", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var ch in SafeDirs(realm))
                    {
                        string cn = Path.GetFileName(ch);
                        if (cn.Equals("SavedVariables", StringComparison.OrdinalIgnoreCase)) continue;
                        var ci = new CharInfo { Account = Path.GetFileName(acc), Realm = rn, Name = cn, Dir = ch };
                        DateTime mod = Directory.GetLastWriteTime(ch);
                        try
                        {
                            foreach (var f in Directory.GetFiles(ch)) { var t = File.GetLastWriteTime(f); if (t > mod) mod = t; }
                            string sv = Path.Combine(ch, "SavedVariables");
                            if (Directory.Exists(sv))
                            {
                                var luas = Directory.GetFiles(sv, "*.lua");
                                ci.AddonFiles = luas.Length;
                                foreach (var f in luas) { var t = File.GetLastWriteTime(f); if (t > mod) mod = t; }
                            }
                        }
                        catch { }
                        ci.Modified = mod;
                        res.Add(ci);
                    }
                }
            }
            return res;
        }

        static IEnumerable<string> SafeDirs(string d)
        {
            try { return Directory.GetDirectories(d); } catch { return new string[0]; }
        }

        public static Process[] RunningGame()
        {
            var names = new[] { "Wow", "WowT", "WowB", "WowClassic", "WowClassicT", "WowClassicB", "Wow-64" };
            var list = new List<Process>();
            foreach (var n in names) { try { list.AddRange(Process.GetProcessesByName(n)); } catch { } }
            return list.ToArray();
        }

        // ── файлові операції ──
        public static void CopyFile(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
            File.Copy(src, dst, true);
            // свіжа дата модифікації — щоб гра вважала локальний файл новішим за серверну копію
            try { File.SetLastWriteTime(dst, DateTime.Now); } catch { }
        }

        public static int CopyDir(string src, string dst)
        {
            int n = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) { CopyFile(f, Path.Combine(dst, Path.GetFileName(f))); n++; }
            foreach (var d in Directory.GetDirectories(src)) n += CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
            return n;
        }

        static void BackupCopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src)) BackupCopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        public static string BackupRoot(Flavour fl) { return Path.Combine(fl.Dir, "WTF_Backups"); }

        static bool KnownEntry(string name, bool isDir)
        {
            foreach (var c in Categories)
            {
                if (isDir && c.DirName != null && c.DirName.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
                if (!isDir && c.MatchFile != null && c.MatchFile(name)) return true;
            }
            return false;
        }

        /// Головна операція: копіювання з src у dst.
        public static void CopyCharacter(Flavour fl, CharInfo src, CharInfo dst, HashSet<string> cats, string backupDir, Action<string> log)
        {
            // 1. бекап цілі
            string bk = Path.Combine(backupDir, dst.Account, dst.Realm, dst.Name);
            BackupCopyDir(dst.Dir, bk);
            log("   бекап → " + bk);

            // 2. файли за категоріями
            foreach (var c in Categories)
            {
                if (!cats.Contains(c.Id)) continue;
                if (c.MatchFile != null)
                {
                    var files = Directory.GetFiles(src.Dir).Where(f => c.MatchFile(Path.GetFileName(f))).ToList();
                    foreach (var f in files) CopyFile(f, Path.Combine(dst.Dir, Path.GetFileName(f)));
                    log(files.Count > 0 ? "   ✔ " + c.Title + " (" + files.Count + " файл.)" : "   – " + c.Title + ": у джерела немає файлу, пропущено");
                }
                else if (c.DirName != null)
                {
                    string sd = Path.Combine(src.Dir, c.DirName);
                    if (Directory.Exists(sd)) log("   ✔ " + c.Title + " (" + CopyDir(sd, Path.Combine(dst.Dir, c.DirName)) + " файл.)");
                    else log("   – " + c.Title + ": у джерела немає, пропущено");
                }
            }

            if (cats.Contains("other"))
            {
                int n = 0;
                foreach (var f in Directory.GetFiles(src.Dir))
                    if (!KnownEntry(Path.GetFileName(f), false)) { CopyFile(f, Path.Combine(dst.Dir, Path.GetFileName(f))); n++; }
                foreach (var d in Directory.GetDirectories(src.Dir))
                    if (!KnownEntry(Path.GetFileName(d), true)) n += CopyDir(d, Path.Combine(dst.Dir, Path.GetFileName(d)));
                log("   ✔ Усе інше (" + n + " файл.)");
            }

            // 3. профілі Ace3 у спільних SavedVariables акаунта
            if (cats.Contains("profiles"))
            {
                if (!src.Account.Equals(dst.Account, StringComparison.OrdinalIgnoreCase))
                    log("   – Профілі Ace3: персонажі на різних акаунтах WoW (" + src.Account + " → " + dst.Account + "), пропущено");
                else
                {
                    string accSv = Path.Combine(dst.AccountDir, "SavedVariables");
                    var changed = Ace.RemapProfiles(accSv, src.AceKey, dst.AceKey, Path.Combine(backupDir, dst.Account, "SavedVariables"));
                    log(changed.Count > 0 ? "   ✔ Профілі аддонів: " + string.Join(", ", changed) : "   – Профілі Ace3: у джерела не знайдено призначених профілів");
                }
            }
        }

        public static void DisableSync(Flavour fl, string backupDir, Action<string> log)
        {
            string cfg = Path.Combine(fl.Wtf, "Config.wtf");
            var lines = File.Exists(cfg) ? File.ReadAllLines(cfg, Encoding.UTF8).ToList() : new List<string>();
            if (File.Exists(cfg))
            {
                Directory.CreateDirectory(backupDir);
                string b = Path.Combine(backupDir, "Config.wtf");
                if (!File.Exists(b)) File.Copy(cfg, b);
            }
            foreach (var cvar in new[] { "synchronizeSettings", "synchronizeConfig", "synchronizeBindings", "synchronizeMacros" })
            {
                string newLine = "SET " + cvar + " \"0\"";
                int idx = lines.FindIndex(l => Regex.IsMatch(l, "^\\s*SET\\s+" + cvar + "\\s", RegexOptions.IgnoreCase));
                if (idx >= 0) lines[idx] = newLine; else lines.Add(newLine);
            }
            File.WriteAllLines(cfg, lines, new UTF8Encoding(false));
            log("✔ Серверну синхронізацію вимкнено в Config.wtf");
        }
    }

    // ───────────────────────────── Профілі Ace3 (AceDB profileKeys) ─────────────────────────────
    static class Ace
    {
        static string LuaEsc(string s) { return s.Replace("\\", "\\\\").Replace("\"", "\\\""); }

        public static List<string> RemapProfiles(string accSvDir, string srcKey, string dstKey, string backupDir)
        {
            var changed = new List<string>();
            if (!Directory.Exists(accSvDir)) return changed;
            var utf8 = new UTF8Encoding(false);
            foreach (var f in Directory.GetFiles(accSvDir, "*.lua"))
            {
                string text;
                try { text = File.ReadAllText(f, utf8); } catch { continue; }
                if (text.IndexOf("\"profileKeys\"", StringComparison.Ordinal) < 0) continue;
                int count = 0;
                string nt = RemapText(text, srcKey, dstKey, ref count);
                if (count > 0 && nt != text)
                {
                    Directory.CreateDirectory(backupDir);
                    string b = Path.Combine(backupDir, Path.GetFileName(f));
                    if (!File.Exists(b)) File.Copy(f, b);
                    File.WriteAllText(f, nt, utf8);
                    changed.Add(Path.GetFileNameWithoutExtension(f));
                }
            }
            return changed;
        }

        static string RemapText(string text, string src, string dst, ref int changes)
        {
            var rx = new Regex("\\[\"profileKeys\"\\]\\s*=\\s*\\{");
            var sb = new StringBuilder();
            int pos = 0;
            foreach (Match m in rx.Matches(text))
            {
                int start = m.Index + m.Length;
                if (start < pos) continue;
                int end = FindClose(text, start);
                if (end < 0) continue;
                string body = text.Substring(start, end - start);
                string nb = RemapBody(body, src, dst, ref changes);
                sb.Append(text, pos, start - pos);
                sb.Append(nb);
                pos = end;
            }
            sb.Append(text, pos, text.Length - pos);
            return sb.ToString();
        }

        static int FindClose(string t, int i)
        {
            int depth = 1;
            for (; i < t.Length; i++)
            {
                char c = t[i];
                if (c == '"')
                {
                    for (i++; i < t.Length; i++) { if (t[i] == '\\') { i++; continue; } if (t[i] == '"') break; }
                }
                else if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) return i; }
            }
            return -1;
        }

        const string StrVal = "(\"(?:[^\"\\\\]|\\\\.)*\")";

        static string RemapBody(string body, string src, string dst, ref int changes)
        {
            var sm = Regex.Match(body, "\\[\"" + Regex.Escape(LuaEsc(src)) + "\"\\]\\s*=\\s*" + StrVal);
            if (!sm.Success) return body;
            string val = sm.Groups[1].Value;
            string repl = "[\"" + LuaEsc(dst) + "\"] = " + val;

            var dm = Regex.Match(body, "\\[\"" + Regex.Escape(LuaEsc(dst)) + "\"\\]\\s*=\\s*" + StrVal);
            if (dm.Success)
            {
                if (dm.Value == repl) return body;
                changes++;
                return body.Substring(0, dm.Index) + repl + body.Substring(dm.Index + dm.Length);
            }
            int lineStart = sm.Index == 0 ? 0 : body.LastIndexOf('\n', sm.Index - 1) + 1;
            string indent = body.Substring(lineStart, sm.Index - lineStart);
            if (indent.Trim().Length > 0) indent = "\t\t";
            string nl = body.Contains("\r\n") ? "\r\n" : "\n";
            changes++;
            return body.Insert(lineStart, indent + repl + "," + nl);
        }
    }

    // ───────────────────────────── Сучасний діалог вибору папки ─────────────────────────────
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRCW { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

        public static string Pick(IWin32Window owner, string title, string initial)
        {
            try
            {
                var dlg = (IFileOpenDialog)new FileOpenDialogRCW();
                dlg.SetOptions(0x20 | 0x40 | 0x800); // PICKFOLDERS | FORCEFILESYSTEM | PATHMUSTEXIST
                dlg.SetTitle(title);
                if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                {
                    try
                    {
                        IShellItem si;
                        SHCreateItemFromParsingName(initial, IntPtr.Zero, typeof(IShellItem).GUID, out si);
                        dlg.SetFolder(si);
                    }
                    catch { }
                }
                if (dlg.Show(owner != null ? owner.Handle : IntPtr.Zero) != 0) return null;
                IShellItem res; dlg.GetResult(out res);
                string path; res.GetDisplayName(0x80058000, out path); // SIGDN_FILESYSPATH
                return path;
            }
            catch
            {
                using (var fb = new FolderBrowserDialog { Description = title, SelectedPath = initial ?? "" })
                    return fb.ShowDialog(owner) == DialogResult.OK ? fb.SelectedPath : null;
            }
        }
    }

    // ───────────────────────────── Інтерфейс ─────────────────────────────
    class MainForm : Form
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        Dictionary<string, string> settings = AppSettings.Load();
        List<Flavour> flavours = new List<Flavour>();
        List<CharInfo> chars = new List<CharInfo>();
        string wowPath;
        float S = 1f;

        TextBox tbPath, tbSrcFilter, tbDstFilter, tbLog;
        ComboBox cbFlavour;
        ListView lvSrc, lvDst;
        Button btnCopy;
        Label lblSummary;
        readonly Dictionary<string, CheckBox> catBoxes = new Dictionary<string, CheckBox>();
        ToolTip tip = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300 };
        bool suppress;

        static readonly Color Accent = Color.FromArgb(0, 112, 221);

        public MainForm()
        {
            using (var g = CreateGraphics()) S = g.DpiX / 96f;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "WoW Settings Copier — перенесення налаштувань між персонажами";
            Font = new Font("Segoe UI", 9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1180, 720);
            MinimumSize = new Size(900, 560);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
            Controls.Add(root);

            // ── верхня панель
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.Controls.Add(new Label { Text = "Папка WoW:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 0) }, 0, 0);
            tbPath = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 6, 3) };
            top.Controls.Add(tbPath, 1, 0);
            var btnPick = new Button { Text = "Змінити…", AutoSize = true };
            btnPick.Click += (s, e) => PickPath();
            top.Controls.Add(btnPick, 2, 0);
            top.Controls.Add(new Label { Text = "Версія:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(12, 6, 6, 0) }, 3, 0);
            cbFlavour = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Margin = new Padding(0, 3, 6, 3) };
            cbFlavour.SelectedIndexChanged += (s, e) => { if (!suppress) LoadChars(); };
            top.Controls.Add(cbFlavour, 4, 0);
            var btnRefresh = new Button { Text = "⟳ Оновити", AutoSize = true };
            btnRefresh.Click += (s, e) => LoadChars();
            top.Controls.Add(btnRefresh, 5, 0);
            root.Controls.Add(top, 0, 0);

            // ── середина: джерело | опції | ціль
            var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
            root.Controls.Add(mid, 0, 1);

            var gSrc = new GroupBox { Text = "1. Звідки копіювати", Dock = DockStyle.Fill, Padding = new Padding(8) };
            lvSrc = MakeList(false);
            tbSrcFilter = new TextBox { Dock = DockStyle.Top };
            tbSrcFilter.TextChanged += (s, e) => FillLists();
            gSrc.Controls.Add(lvSrc);
            gSrc.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
            gSrc.Controls.Add(tbSrcFilter);
            lvSrc.SelectedIndexChanged += (s, e) => { if (!suppress) { FillDst(); UpdateState(); } };
            mid.Controls.Add(gSrc, 0, 0);

            var gOpt = new GroupBox { Text = "2. Що копіювати", Dock = DockStyle.Fill, Padding = new Padding(8) };
            var opt = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            var links = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
            var lAll = new LinkLabel { Text = "усе", AutoSize = true };
            lAll.LinkClicked += (s, e) => { foreach (var kv in catBoxes) if (kv.Key != "nosync") kv.Value.Checked = true; };
            var lNone = new LinkLabel { Text = "нічого", AutoSize = true };
            lNone.LinkClicked += (s, e) => { foreach (var cb in catBoxes.Values) cb.Checked = false; };
            links.Controls.Add(new Label { Text = "Вибрати:", AutoSize = true });
            links.Controls.Add(lAll); links.Controls.Add(lNone);
            opt.Controls.Add(links);
            foreach (var c in Wow.Categories)
            {
                if (c.Id == "nosync") opt.Controls.Add(new Label { Text = "Додатково:", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 10, 0, 2) });
                var cb = new CheckBox { Text = c.Title, Checked = c.DefaultOn, AutoSize = true, MaximumSize = new Size((int)(250 * S), 0), Margin = new Padding(0, 2, 0, 2) };
                string saved;
                if (settings.TryGetValue("cat." + c.Id, out saved)) cb.Checked = saved == "1";
                tip.SetToolTip(cb, c.Hint);
                cb.CheckedChanged += (s, e) => UpdateState();
                catBoxes[c.Id] = cb;
                opt.Controls.Add(cb);
            }
            btnCopy = new Button
            {
                Text = "Копіювати  →", Height = (int)(40 * S), Dock = DockStyle.Bottom,
                BackColor = Accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 11f)
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => DoCopy();
            lblSummary = new Label { Dock = DockStyle.Bottom, Height = (int)(54 * S), ForeColor = Color.DimGray, TextAlign = ContentAlignment.BottomLeft };
            gOpt.Controls.Add(opt);
            gOpt.Controls.Add(lblSummary);
            gOpt.Controls.Add(btnCopy);
            mid.Controls.Add(gOpt, 1, 0);

            var gDst = new GroupBox { Text = "3. Куди копіювати (можна кількох)", Dock = DockStyle.Fill, Padding = new Padding(8) };
            lvDst = MakeList(true);
            tbDstFilter = new TextBox { Dock = DockStyle.Top };
            tbDstFilter.TextChanged += (s, e) => FillDst();
            var dstLinks = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            var dAll = new LinkLabel { Text = "позначити всіх", AutoSize = true };
            dAll.LinkClicked += (s, e) => SetAllDst(true);
            var dNone = new LinkLabel { Text = "зняти позначки", AutoSize = true };
            dNone.LinkClicked += (s, e) => SetAllDst(false);
            dstLinks.Controls.Add(dAll); dstLinks.Controls.Add(dNone);
            gDst.Controls.Add(lvDst);
            gDst.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
            gDst.Controls.Add(tbDstFilter);
            gDst.Controls.Add(dstLinks);
            lvDst.ItemChecked += (s, e) => { if (!suppress) UpdateState(); };
            mid.Controls.Add(gDst, 2, 0);

            // ── низ: лог + кнопки
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0, 6, 0, 0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tbLog = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f), BackColor = Color.FromArgb(248, 248, 248) };
            bottom.Controls.Add(tbLog, 0, 0);
            var side = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0) };
            var bBackups = new Button { Text = "Папка бекапів", Width = (int)(170 * S), Height = (int)(30 * S) };
            bBackups.Click += (s, e) => OpenBackups();
            var bOpenSrc = new Button { Text = "Відкрити папку джерела", Width = (int)(170 * S), Height = (int)(30 * S) };
            bOpenSrc.Click += (s, e) => { var c = SelectedSrc(); if (c != null) Process.Start("explorer.exe", "\"" + c.Dir + "\""); };
            var bHelp = new Button { Text = "Довідка", Width = (int)(170 * S), Height = (int)(30 * S) };
            bHelp.Click += (s, e) => ShowHelp();
            side.Controls.Add(bBackups); side.Controls.Add(bOpenSrc); side.Controls.Add(bHelp);
            bottom.Controls.Add(side, 1, 0);
            root.Controls.Add(bottom, 0, 2);

            ResumeLayout(false);
            PerformLayout();

            Load += (s, e) =>
            {
                SendMessage(tbSrcFilter.Handle, 0x1501, (IntPtr)1, "Пошук персонажа або сервера…");
                SendMessage(tbDstFilter.Handle, 0x1501, (IntPtr)1, "Пошук персонажа або сервера…");
            };
            Shown += (s, e) => Startup();
            FormClosing += (s, e) => SaveSettings();
            UpdateState();
        }

        ListView MakeList(bool checkboxes)
        {
            var lv = new ListView
            {
                Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false,
                MultiSelect = false, CheckBoxes = checkboxes, ShowGroups = true
            };
            lv.Columns.Add("Персонаж", (int)(130 * S));
            lv.Columns.Add("Аддонів", (int)(62 * S), HorizontalAlignment.Right);
            lv.Columns.Add("Змінено", (int)(115 * S));
            lv.Columns.Add("Акаунт", (int)(110 * S));
            if (checkboxes)
                lv.ItemSelectionChanged += (s, e) => { };
            return lv;
        }

        void Log(string s)
        {
            tbLog.AppendText((tbLog.TextLength > 0 ? Environment.NewLine : "") + s);
        }

        // ── старт і шлях
        void Startup()
        {
            string saved;
            settings.TryGetValue("wowPath", out saved);
            if (!string.IsNullOrEmpty(saved) && Wow.FindFlavours(saved).Count > 0) { SetPath(saved); return; }

            string auto = Wow.AutoDetect();
            if (auto != null)
            {
                var r = MessageBox.Show(this, "Знайдено World of Warcraft тут:\n\n" + auto + "\n\nВикористати цю папку?",
                    "Папка WoW", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) { SetPath(auto); return; }
            }
            else
            {
                MessageBox.Show(this, "Вкажи папку, де встановлено World of Warcraft\n(наприклад «C:\\Program Files (x86)\\World of Warcraft» або папку _retail_).",
                    "Папка WoW", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            PickPath();
        }

        void PickPath()
        {
            while (true)
            {
                string p = FolderPicker.Pick(this, "Вибери папку World of Warcraft", wowPath ?? @"C:\Program Files (x86)");
                if (p == null) { if (wowPath == null) Log("Папку WoW не вибрано. Натисни «Змінити…» вгорі."); return; }
                if (Wow.FindFlavours(p).Count > 0) { SetPath(p); return; }
                var r = MessageBox.Show(this, "У цій папці не знайдено WTF\\Account.\n\nВибери корінь World of Warcraft або папку _retail_.\n" +
                    "(Персонажі з'являються після першого входу ними в гру.)", "Не схоже на папку WoW", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                if (r != DialogResult.Retry) return;
            }
        }

        void SetPath(string p)
        {
            wowPath = p;
            tbPath.Text = p;
            settings["wowPath"] = p;
            SaveSettings();
            flavours = Wow.FindFlavours(p);
            suppress = true;
            cbFlavour.Items.Clear();
            foreach (var f in flavours) cbFlavour.Items.Add(f);
            string savedFl;
            settings.TryGetValue("flavour", out savedFl);
            int idx = flavours.FindIndex(f => f.Folder.Equals(savedFl ?? "_retail_", StringComparison.OrdinalIgnoreCase));
            cbFlavour.SelectedIndex = flavours.Count == 0 ? -1 : Math.Max(0, idx);
            suppress = false;
            LoadChars();
        }

        Flavour CurFlavour { get { return cbFlavour.SelectedItem as Flavour; } }

        void LoadChars()
        {
            var fl = CurFlavour;
            if (fl == null) { chars.Clear(); FillLists(); return; }
            settings["flavour"] = fl.Folder;
            chars = Wow.LoadCharacters(fl).OrderBy(c => c.Realm).ThenBy(c => c.Name).ToList();
            FillLists();
            Log("Знайдено персонажів (" + fl.Title + "): " + chars.Count);
        }

        bool Matches(CharInfo c, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter)) return true;
            filter = filter.Trim();
            return c.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   c.Realm.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        ListViewItem MakeItem(CharInfo c, ListView lv)
        {
            var it = new ListViewItem(c.Name) { Tag = c };
            it.SubItems.Add(c.AddonFiles.ToString());
            it.SubItems.Add(c.Modified.ToString("dd.MM.yyyy HH:mm"));
            it.SubItems.Add(c.Account);
            string g = c.Realm;
            ListViewGroup grp = lv.Groups.Cast<ListViewGroup>().FirstOrDefault(x => x.Header == g);
            if (grp == null) { grp = new ListViewGroup(g, g); lv.Groups.Add(grp); }
            it.Group = grp;
            return it;
        }

        void FillLists()
        {
            var sel = SelectedSrc();
            suppress = true;
            lvSrc.BeginUpdate();
            lvSrc.Items.Clear(); lvSrc.Groups.Clear();
            foreach (var c in chars.Where(c => Matches(c, tbSrcFilter.Text)))
            {
                var it = MakeItem(c, lvSrc);
                lvSrc.Items.Add(it);
                if (sel != null && sel.Id == c.Id) it.Selected = true;
            }
            lvSrc.EndUpdate();
            suppress = false;
            FillDst();
            UpdateState();
        }

        HashSet<string> checkedDst = new HashSet<string>();

        void FillDst()
        {
            // зберегти позначки між фільтруваннями
            foreach (ListViewItem it in lvDst.Items)
            {
                var c = (CharInfo)it.Tag;
                if (it.Checked) checkedDst.Add(c.Id); else checkedDst.Remove(c.Id);
            }
            var src = SelectedSrc();
            suppress = true;
            lvDst.BeginUpdate();
            lvDst.Items.Clear(); lvDst.Groups.Clear();
            foreach (var c in chars.Where(c => Matches(c, tbDstFilter.Text)))
            {
                if (src != null && src.Id == c.Id) continue; // самого себе не показуємо
                var it = MakeItem(c, lvDst);
                it.Checked = checkedDst.Contains(c.Id);
                lvDst.Items.Add(it);
            }
            lvDst.EndUpdate();
            suppress = false;
        }

        void SetAllDst(bool on)
        {
            suppress = true;
            foreach (ListViewItem it in lvDst.Items) it.Checked = on;
            suppress = false;
            UpdateState();
        }

        CharInfo SelectedSrc()
        {
            return lvSrc != null && lvSrc.SelectedItems.Count > 0 ? (CharInfo)lvSrc.SelectedItems[0].Tag : null;
        }

        List<CharInfo> CheckedDst()
        {
            var src = SelectedSrc();
            var ids = new HashSet<string>(checkedDst);
            foreach (ListViewItem it in lvDst.Items)
            {
                var c = (CharInfo)it.Tag;
                if (it.Checked) ids.Add(c.Id); else ids.Remove(c.Id);
            }
            return chars.Where(c => ids.Contains(c.Id) && (src == null || c.Id != src.Id)).ToList();
        }

        HashSet<string> SelectedCats()
        {
            return new HashSet<string>(catBoxes.Where(kv => kv.Value.Checked).Select(kv => kv.Key));
        }

        void UpdateState()
        {
            if (btnCopy == null || lvDst == null) return;
            var src = SelectedSrc();
            var dst = CheckedDst();
            var cats = SelectedCats();
            cats.Remove("nosync");
            btnCopy.Enabled = src != null && dst.Count > 0 && (cats.Count > 0 || catBoxes["nosync"].Checked);
            btnCopy.BackColor = btnCopy.Enabled ? Accent : Color.Silver;
            if (src == null) lblSummary.Text = "Вибери персонажа ліворуч.";
            else if (dst.Count == 0) lblSummary.Text = "З: " + src.Name + " (" + src.Realm + ")\nПозначай персонажів праворуч.";
            else lblSummary.Text = "З: " + src.Name + " (" + src.Realm + ")\nНа: " +
                    (dst.Count <= 3 ? string.Join(", ", dst.Select(d => d.Name)) : dst.Count + " персонажів");
        }

        // ── копіювання
        void DoCopy()
        {
            var fl = CurFlavour;
            var src = SelectedSrc();
            var dst = CheckedDst();
            var cats = SelectedCats();
            if (fl == null || src == null || dst.Count == 0) return;

            var running = Wow.RunningGame();
            if (running.Length > 0)
            {
                var r = MessageBox.Show(this, "World of Warcraft зараз запущено!\n\nГра перезаписує ці файли при виході з персонажа, тож скопійоване може загубитися.\n" +
                    "Краще закрий гру повністю і натисни «Повторити».", "Гра запущена", MessageBoxButtons.AbortRetryIgnore, MessageBoxIcon.Warning);
                if (r == DialogResult.Abort) return;
                if (r == DialogResult.Retry) { DoCopy(); return; }
            }

            string what = string.Join("\n", Wow.Categories.Where(c => cats.Contains(c.Id)).Select(c => "  • " + c.Title));
            string who = string.Join("\n", dst.Take(12).Select(d => "  • " + d.Name + " — " + d.Realm)) + (dst.Count > 12 ? "\n  …і ще " + (dst.Count - 12) : "");
            var ok = MessageBox.Show(this, "Скопіювати з  " + src.Name + " — " + src.Realm + "\n\nна:\n" + who + "\n\nЩо саме:\n" + what +
                "\n\nПоточні налаштування цілей буде збережено в бекап.", "Підтвердження", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (ok != DialogResult.OK) return;

            string backupDir = Path.Combine(Wow.BackupRoot(fl), DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Log("");
            Log("════ " + DateTime.Now.ToString("HH:mm:ss") + "  " + src.Name + " (" + src.Realm + ") → " + dst.Count + " перс.");
            int okCount = 0;
            Cursor = Cursors.WaitCursor;
            try
            {
                foreach (var d in dst)
                {
                    Log("→ " + d.Name + " (" + d.Realm + ")");
                    try
                    {
                        Wow.CopyCharacter(fl, src, d, cats, backupDir, Log);
                        okCount++;
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Log("   ✖ Немає доступу: " + ex.Message + "\n   Спробуй запустити програму від імені адміністратора.");
                    }
                    catch (Exception ex) { Log("   ✖ Помилка: " + ex.Message); }
                    Application.DoEvents();
                }
                if (cats.Contains("nosync"))
                {
                    try { Wow.DisableSync(fl, backupDir, Log); } catch (Exception ex) { Log("✖ Config.wtf: " + ex.Message); }
                }
            }
            finally { Cursor = Cursors.Default; }

            Log("Готово: " + okCount + " з " + dst.Count + ". Бекап: " + backupDir);
            SaveSettings();
            LoadChars();
            MessageBox.Show(this, okCount == dst.Count
                    ? "Готово! Налаштування скопійовано на " + okCount + " перс.\n\nЗаходь у гру цими персонажами."
                    : "Скопійовано на " + okCount + " з " + dst.Count + ". Деталі — у журналі внизу.",
                "Готово", MessageBoxButtons.OK, okCount == dst.Count ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        void OpenBackups()
        {
            var fl = CurFlavour;
            if (fl == null) return;
            string b = Wow.BackupRoot(fl);
            if (!Directory.Exists(b)) { MessageBox.Show(this, "Бекапів ще немає — вони з'являться після першого копіювання.", "Бекапи"); return; }
            Process.Start("explorer.exe", "\"" + b + "\"");
        }

        void ShowHelp()
        {
            MessageBox.Show(this,
                "Як користуватися:\n" +
                "1. Повністю закрий World of Warcraft.\n" +
                "2. Ліворуч вибери персонажа, з якого копіювати.\n" +
                "3. Посередині — що саме копіювати (наведи мишку на пункт, щоб побачити підказку).\n" +
                "4. Праворуч познач одного або кількох персонажів.\n" +
                "5. «Копіювати →».\n\n" +
                "Персонаж з'являється у списку після того, як ти хоч раз зайшов ним у гру.\n\n" +
                "Що НЕ переноситься: які саме спели стоять на кнопках панелей дій — це зберігається на сервері Blizzard " +
                "(для цього є аддон на зразок MySlot).\n\n" +
                "Бекапи: перед кожним копіюванням поточні файли цілей зберігаються в\n<папка версії>\\WTF_Backups\\<дата>\\. " +
                "Щоб відкотитися, скопіюй звідти папку персонажа назад у WTF\\Account\\...\n\n" +
                "Якщо після входу бінди/макроси повернулися старі — повтори копіювання з пунктом «Вимкнути серверну синхронізацію».",
                "Довідка", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void SaveSettings()
        {
            foreach (var kv in catBoxes) settings["cat." + kv.Key] = kv.Value.Checked ? "1" : "0";
            AppSettings.Save(settings);
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => MessageBox.Show("Помилка: " + e.Exception.Message, "WoW Settings Copier", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Application.Run(new MainForm());
        }
    }
}
