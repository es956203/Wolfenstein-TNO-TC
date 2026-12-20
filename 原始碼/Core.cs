using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

static class Log { public static Action<string> W = s => Console.WriteLine(s); }

// Everything the tool needs lives in "<tool folder>\資料"; the tool folder itself sits in the game folder.
static class Paths {
    public static readonly string Home = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    public static readonly string Data = Path.Combine(Home, "資料");
    public static readonly string TcLang = Path.Combine(Data, "繁中文本.lang");
    public static readonly string EnLang = Path.Combine(Data, "英文文本.lang");
    // Names inside the game folder. bink2w64.dll loads "TNO_TCPatch\TNO_TCPatch.dll", which reads its three
    // data files from its own folder (names patched into both dlls 2026-12-05; was ali213\ali213.*).
    public const string PatchDir = "TNO_TCPatch", PatchDll = "TNO_TCPatch.dll", OldDir = "ali213";
    public const string TextFile = "TNO_text.dat", FontFile = "TNO_font.fnt", TexFile = "TNO_font.dds";
    public static readonly string AliDll = Path.Combine(Data, PatchDll);
    public static readonly string Bink = Path.Combine(Data, "bink2w64.dll");
    public static readonly string Settings = Path.Combine(Data, "設定.txt");
    public static readonly string Report = Path.Combine(Data, "檢查報告.txt");
    public static readonly string Preview = Path.Combine(Data, "字型預覽.png");
    public static readonly string Backup = Path.Combine(Data, "備份");
    public static readonly string Output = Path.Combine(Data, "輸出");
    public static readonly string ReleaseZip = Path.Combine(Home, "德軍總部_新秩序_繁中補丁_玩家安裝包.zip");
}

class Project {
    public List<LangItem> En, Tc; public Dictionary<string, LangItem> EnMap;
    public List<string> Errors = new List<string>(); public List<Issue> Issues = new List<Issue>();
}

static class Core {
    // ---------- settings ----------
    public static Dictionary<string, string> Cfg = LoadSettings();
    static Dictionary<string, string> LoadSettings() {
        var c = new Dictionary<string, string> { { "font", "Microsoft JhengHei" }, { "size", "28" }, { "bold", "1" }, { "game", "" } };
        try {
            if (File.Exists(Paths.Settings)) foreach (string l in File.ReadAllLines(Paths.Settings, Encoding.UTF8)) {
                string s = l.Trim(); int k = s.IndexOf('='); if (s.StartsWith("#") || k < 0) continue;
                c[s.Substring(0, k).Trim().ToLower()] = s.Substring(k + 1).Trim();
            }
        } catch { }
        return c;
    }
    public static void SaveSettings() {
        Directory.CreateDirectory(Paths.Data);
        var sb = new StringBuilder("# 繁中補丁工具設定（通常不用手動改，工具視窗裡就能設定）\r\n");
        foreach (var kv in Cfg) sb.Append(kv.Key + "=" + kv.Value + "\r\n");
        File.WriteAllText(Paths.Settings, sb.ToString(), new UTF8Encoding(true));
    }

    // ---------- locations ----------
    public static bool IsGameDir(string d) { return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "WolfNewOrder_x64.exe")); }
    public static string GameDir() {
        string g = Cfg["game"];
        if (IsGameDir(g)) return g;
        string parent = Path.GetDirectoryName(Paths.Home);
        return IsGameDir(parent) ? parent : null;
    }

    // Missing data files (also tries to pick them up from an old "claude" folder next to the tool)
    public static List<string> EnsureData() {
        Directory.CreateDirectory(Paths.Data);
        string game = GameDir();
        if (game != null) {
            string old = Path.Combine(game, "claude");
            if (Directory.Exists(old)) {
                Func<string, string> find = pat => Directory.GetFiles(old, "*.lang").FirstOrDefault(f => Path.GetFileName(f).Contains(pat));
                CopyIfMissing(find("繁中"), Paths.TcLang);
                CopyIfMissing(find("英文"), Paths.EnLang);
                // (ali213.dll / bink2w64.dll are not picked up from there any more: ours have patched file names)
            }
        }
        var missing = new List<string>();
        if (!File.Exists(Paths.TcLang)) missing.Add("資料\\繁中文本.lang（你的繁中翻譯）");
        if (!File.Exists(Paths.EnLang)) missing.Add("資料\\英文文本.lang（英文原文）");
        if (!File.Exists(Paths.AliDll)) missing.Add("資料\\" + Paths.PatchDll + "（補丁程式，改自遊俠 ali213.dll）");
        if (!File.Exists(Paths.Bink)) missing.Add("資料\\bink2w64.dll（遊俠補丁載入器）");
        return missing;
    }
    static void CopyIfMissing(string src, string dst) { if (src != null && File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst); }

    // ---------- load & check ----------
    public static Project Load() {
        var p = new Project();
        p.Tc = LangFile.Read(Paths.TcLang, p.Errors);
        p.En = File.Exists(Paths.EnLang) ? LangFile.Read(Paths.EnLang, new List<string>()) : new List<LangItem>();
        p.EnMap = new Dictionary<string, LangItem>(); foreach (var e in p.En) p.EnMap[e.Key] = e;
        if (p.En.Count > 0) p.Issues = Checker.Run(p.EnMap, p.Tc);
        Checker.WriteReport(Paths.Report, p.Issues, p.Errors, Paths.TcLang);
        return p;
    }
    public static string Summary(Project p) {
        var sb = new StringBuilder();
        if (p.Errors.Count > 0) {
            sb.Append("格式錯誤 " + p.Errors.Count + " 處（必須修正才能打包）：\r\n");
            foreach (var e in p.Errors.Take(10)) sb.Append("  " + e + "\r\n");
        }
        var parts = Checker.Kinds.Select(k => new { k, n = p.Issues.Count(i => i.Kind == k) }).Where(x => x.n > 0).Select(x => x.k + " " + x.n).ToList();
        sb.Append(parts.Count == 0 ? "檢查結果：沒有發現問題。" : "檢查結果：" + string.Join("、", parts) + "（詳見「檢查報告」或編輯器的篩選）");
        return sb.ToString();
    }

    // ---------- build ----------
    public static bool Build(Project p) {
        if (p.Errors.Count > 0) { Log.W("因為有格式錯誤，沒有打包。請在編輯器修正，或打開「檢查報告」看是第幾行。"); return false; }
        var tcMap = new Dictionary<string, LangItem>(); foreach (var t in p.Tc) tcMap[t.Key] = t;
        var entries = new List<TextTable.Entry>();
        foreach (var e in p.En) { LangItem t; entries.Add(new TextTable.Entry { Key = e.Key, Value = LangFile.ToGame(tcMap.TryGetValue(e.Key, out t) ? t.Raw : e.Raw), Extra = "" }); }
        foreach (var t in p.Tc) if (!p.EnMap.ContainsKey(t.Key)) entries.Add(new TextTable.Entry { Key = t.Key, Value = LangFile.ToGame(t.Raw), Extra = "" });
        if (Directory.Exists(Paths.Output)) Directory.Delete(Paths.Output, true);
        string ad = Path.Combine(Paths.Output, Paths.PatchDir); Directory.CreateDirectory(ad);
        File.WriteAllBytes(Path.Combine(ad, Paths.TextFile), Container.Pack(TextTable.Build(entries)));
        var back = TextTable.Parse(Container.Unpack(File.ReadAllBytes(Path.Combine(ad, Paths.TextFile))));
        if (back.Count != entries.Count) throw new Exception("自我檢查失敗：條目數不一致");
        float px; if (!float.TryParse(Cfg["size"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out px)) px = 28;
        FontGen.PreviewPath = Paths.Preview;
        string ls; float lsv;
        FontGen.Frames = Cfg.TryGetValue("fontframe", out ls) && ls == "1";
        if (Cfg.TryGetValue("latinscale", out ls) && float.TryParse(ls, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lsv) && lsv > 0.3f && lsv < 3f) FontGen.LatinScale = lsv;
        if (Cfg.TryGetValue("latinspace", out ls) && int.TryParse(ls, out FontGen.LatinSpacing)) { }
        FontGen.Generate(entries.Select(e => e.Value), Cfg["font"], px, Cfg["bold"] != "0", Path.Combine(ad, Paths.TexFile), Path.Combine(ad, Paths.FontFile));
        File.Copy(Paths.AliDll, Path.Combine(ad, Paths.PatchDll), true);
        File.Copy(Paths.Bink, Path.Combine(Paths.Output, "bink2w64.dll"), true);
        Log.W("已打包 " + entries.Count + " 條文本。");
        return true;
    }

    // ---------- install ----------
    public static bool IsInstalled() {
        string g = GameDir(); return g != null && File.Exists(Path.Combine(g, Paths.PatchDir, Paths.TextFile));
    }
    static bool Built() { return File.Exists(Path.Combine(Paths.Output, Paths.PatchDir, Paths.TextFile)); }
    public static void Install() {
        string g = GameDir(); if (g == null) throw new Exception("找不到遊戲資料夾。");
        if (!Built()) throw new Exception("還沒有打包好的補丁。");
        string bink = Path.Combine(g, "bink2w64.dll"), bak = bink + ".original";
        if (!File.Exists(bak) && File.Exists(bink)) File.Copy(bink, bak);
        File.Copy(Path.Combine(Paths.Output, "bink2w64.dll"), bink, true);
        string gd = Path.Combine(g, Paths.PatchDir); Directory.CreateDirectory(gd);
        foreach (string f in Directory.GetFiles(Path.Combine(Paths.Output, Paths.PatchDir))) File.Copy(f, Path.Combine(gd, Path.GetFileName(f)), true);
        // the old ali213\ folder (earlier versions / the SC patch) is no longer loaded by the new bink2w64.dll
        string old = Path.Combine(g, Paths.OldDir);
        if (Directory.Exists(old)) Directory.Delete(old, true);
        Log.W("已安裝到遊戲。");
    }
    public static void Uninstall() {
        string g = GameDir(); if (g == null) throw new Exception("找不到遊戲資料夾。");
        string bink = Path.Combine(g, "bink2w64.dll"), bak = bink + ".original";
        if (File.Exists(bak)) { File.Copy(bak, bink, true); File.Delete(bak); }
        foreach (string d in new[] { Paths.PatchDir, Paths.OldDir }) {
            string gd = Path.Combine(g, d);
            if (Directory.Exists(gd)) Directory.Delete(gd, true);
        }
        Log.W("已還原成原版遊戲（英文）。");
    }

    // ---------- release package for players ----------
    public static void MakeRelease() {
        if (!Built()) throw new Exception("還沒有打包好的補丁。");
        if (File.Exists(Paths.ReleaseZip)) File.Delete(Paths.ReleaseZip);
        using (var zip = System.IO.Compression.ZipFile.Open(Paths.ReleaseZip, System.IO.Compression.ZipArchiveMode.Create)) {
            Action<string, string> add = (src, name) => System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, src, name);
            add(Path.Combine(Paths.Output, "bink2w64.dll"), "bink2w64.dll");
            foreach (string f in Directory.GetFiles(Path.Combine(Paths.Output, Paths.PatchDir))) add(f, Paths.PatchDir + "/" + Path.GetFileName(f));
            var e = zip.CreateEntry("安裝說明.txt");
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(true))) w.Write(PlayerReadme);
        }
        Log.W("已產生玩家安裝包：" + Path.GetFileName(Paths.ReleaseZip));
    }
    const string PlayerReadme =
        "德軍總部：新秩序 繁體中文補丁\r\n\r\n" +
        "【安裝】\r\n" +
        "  把「bink2w64.dll」和「TNO_TCPatch」資料夾複製到遊戲資料夾，選「取代」。\r\n" +
        "  （Steam 對遊戲按右鍵 → 管理 → 瀏覽本機檔案）\r\n" +
        "  如果遊戲資料夾裡有舊版留下的「ali213」資料夾，可以直接刪除。\r\n\r\n" +
        "【檔案說明】\r\n" +
        "  bink2w64.dll              載入器（遊戲啟動時會順便載入補丁）\r\n" +
        "  TNO_TCPatch\\TNO_TCPatch.dll  補丁程式\r\n" +
        "  TNO_TCPatch\\TNO_text.dat     繁中文本\r\n" +
        "  TNO_TCPatch\\TNO_font.fnt     字型座標表\r\n" +
        "  TNO_TCPatch\\TNO_font.dds     字型貼圖\r\n\r\n" +
        "【移除】\r\n" +
        "  刪除「TNO_TCPatch」資料夾，再用 Steam 驗證遊戲檔案完整性。\r\n";

    // ---------- saving from the editor ----------
    static bool backedUpThisSession;
    public static string SaveLang(string text) {
        string tmp = Paths.TcLang + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(true));
        var errs = new List<string>(); LangFile.Read(tmp, errs);
        if (errs.Count > 0) { File.Delete(tmp); return "格式錯誤：" + errs[0]; }
        if (!backedUpThisSession && File.Exists(Paths.TcLang)) {
            Directory.CreateDirectory(Paths.Backup);
            File.Copy(Paths.TcLang, Path.Combine(Paths.Backup, "繁中文本_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".lang"), true);
            foreach (var old in new DirectoryInfo(Paths.Backup).GetFiles("繁中文本_*.lang").OrderByDescending(f => f.Name).Skip(30)) old.Delete();
            backedUpThisSession = true;
        }
        if (File.Exists(Paths.TcLang)) File.Replace(tmp, Paths.TcLang, null); else File.Move(tmp, Paths.TcLang);
        return null;
    }
}
