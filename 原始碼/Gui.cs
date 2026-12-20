using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;

static class Gui {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    public static void Run() {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}

class MainForm : Form {
    Label status; Button btnEdit, btnApply; TextBox log;
    ComboBox fontBox; NumericUpDown sizeBox; CheckBox boldBox;
    Control[] actionButtons;
    bool busy;

    public MainForm() {
        Text = "繁中補丁工具 － 德軍總部：新秩序";
        Font = new Font("Microsoft JhengHei UI", 10f);
        AutoScaleMode = AutoScaleMode.None;
        using (var g = CreateGraphics()) k = g.DpiX / 96f;
        StartPosition = FormStartPosition.CenterScreen;
        var wa = Screen.PrimaryScreen.WorkingArea;
        MinimumSize = new Size(Math.Min(N(600), wa.Width), Math.Min(N(560), wa.Height));
        Size = new Size(Math.Min(N(720), wa.Width * 9 / 10), Math.Min(N(720), wa.Height * 9 / 10));
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(N(18)), AutoSize = false };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);
        Func<Control, Control> add = c => { root.Controls.Add(c); return c; };

        add(new Label { Text = "德軍總部：新秩序　繁體中文補丁工具", Font = new Font(Font.FontFamily, 15f, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, 6) });
        status = (Label)add(new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 0, 0, 12) });

        btnEdit = BigButton("① 編輯翻譯", "在瀏覽器開啟「英文／繁中」對照編輯器。修改會自動儲存。");
        btnEdit.Click += (s, e) => OpenEditor();
        add(btnEdit);
        btnApply = BigButton("② 套用到遊戲", "自動檢查、打包並安裝到遊戲。完成後直接開遊戲就能看到結果。");
        btnApply.Click += (s, e) => RunTask(Apply);
        add(btnApply);

        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6), WrapContents = true };
        var bRelease = SmallButton("產生玩家安裝包", () => RunTask(Release));
        var bReport = SmallButton("檢查報告", () => RunTask(Report));
        var bPreview = SmallButton("字型預覽", () => OpenFile(Paths.Preview, "還沒有字型預覽，請先按「② 套用到遊戲」。"));
        var bRestore = SmallButton("還原原版遊戲", Restore);
        var bFolder = SmallButton("開啟工具資料夾", () => Process.Start("explorer.exe", "\"" + Paths.Home + "\""));
        row.Controls.AddRange(new Control[] { bRelease, bReport, bPreview, bRestore, bFolder });
        add(row);

        var fontGroup = new GroupBox { Text = "遊戲內字型", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(10, 6, 10, 8), Margin = new Padding(0, 4, 0, 8) };
        var fr = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        fontBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = N(220) };
        var fams = new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name).ToList();
        fontBox.Items.AddRange(fams.Cast<object>().ToArray());
        string curFont = Core.Cfg["font"];
        if (!fams.Contains(curFont)) fontBox.Items.Insert(0, curFont);
        fontBox.SelectedItem = curFont;
        sizeBox = new NumericUpDown { Minimum = 18, Maximum = 32, Width = N(60) };
        int sz; sizeBox.Value = int.TryParse(Core.Cfg["size"], out sz) ? Math.Max(18, Math.Min(32, sz)) : 28;
        boldBox = new CheckBox { Text = "粗體", Checked = Core.Cfg["bold"] != "0", AutoSize = true, Margin = new Padding(10, 5, 0, 0) };
        fr.Controls.Add(new Label { Text = "字型", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }); fr.Controls.Add(fontBox);
        fr.Controls.Add(new Label { Text = "大小", AutoSize = true, Margin = new Padding(12, 6, 4, 0) }); fr.Controls.Add(sizeBox);
        fr.Controls.Add(boldBox);
        fr.Controls.Add(new Label { Text = "改完要再按一次「② 套用到遊戲」", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, N(6), 0, 0) });
        fontGroup.Controls.Add(fr);
        add(fontGroup);
        EventHandler saveFont = (s, e) => {
            Core.Cfg["font"] = (string)fontBox.SelectedItem; Core.Cfg["size"] = sizeBox.Value.ToString(); Core.Cfg["bold"] = boldBox.Checked ? "1" : "0";
            try { Core.SaveSettings(); } catch { }
        };
        fontBox.SelectedIndexChanged += saveFont; sizeBox.ValueChanged += saveFont; boldBox.CheckedChanged += saveFont;

        log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = SystemColors.Window, Font = new Font("Microsoft JhengHei UI", 9.5f) };
        add(log);
        root.RowStyles.Clear();
        for (int i = 0; i < root.Controls.Count - 1; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        actionButtons = new Control[] { btnEdit, btnApply, bRelease, bReport, bRestore };
        Log.W = s => { if (IsHandleCreated) BeginInvoke((Action)(() => AppendLog(s))); else AppendLog(s); };
        EditorServer.Saved = () => { if (IsHandleCreated) BeginInvoke((Action)(() => { lastSave = DateTime.Now; RefreshStatus(); })); };
        FormClosing += (s, e) => EditorServer.Stop();
        Shown += (s, e) => Startup();
    }
    DateTime? lastSave;
    float k = 1f;                       // DPI scale factor
    int N(int v) { return (int)(v * k); }
    Size S(int w, int h) { return new Size(N(w), N(h)); }

    Button BigButton(string title, string desc) {
        var b = new Button { Text = title + "\r\n" + desc, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Height = N(66), Margin = new Padding(0, 0, 0, N(8)), Padding = new Padding(N(10), 0, 0, 0) };
        return b;
    }
    Button SmallButton(string text, Action a) {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 0, 8, 6) };
        b.Click += (s, e) => a();
        return b;
    }
    void AppendLog(string s) { log.AppendText(s.Replace("\n", "\r\n").Replace("\r\r", "\r") + "\r\n"); }

    void Startup() {
        if (Core.GameDir() == null) {
            MessageBox.Show(this, "找不到遊戲資料夾。\n\n請把整個工具資料夾放進遊戲資料夾（WolfNewOrder_x64.exe 所在的資料夾），\n或在下一步手動選擇遊戲資料夾。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            using (var d = new FolderBrowserDialog { Description = "請選擇遊戲資料夾（裡面有 WolfNewOrder_x64.exe）" }) {
                if (d.ShowDialog(this) == DialogResult.OK && Core.IsGameDir(d.SelectedPath)) { Core.Cfg["game"] = d.SelectedPath; Core.SaveSettings(); }
            }
        }
        var missing = Core.EnsureData();
        RefreshStatus();
        if (missing.Count > 0) {
            AppendLog("缺少以下檔案，請放進「資料」資料夾後重新開啟工具：\r\n  " + string.Join("\r\n  ", missing));
            btnEdit.Enabled = btnApply.Enabled = false;
            return;
        }
        AppendLog("使用方式：先按「① 編輯翻譯」修改文本，改完按「② 套用到遊戲」，然後開遊戲測試。");
        AppendLog("提醒：鍵名結尾是 _spoken 的「語音稿」不建議翻譯，請保持英文原文（編輯器預設會隱藏它們）。");
    }

    void RefreshStatus() {
        string g = Core.GameDir();
        int n = 0; try { if (File.Exists(Paths.TcLang)) n = File.ReadAllLines(Paths.TcLang).Count(l => l.TrimStart().StartsWith("\"#")); } catch { }
        status.Text = "遊戲資料夾：" + (g == null ? "（未找到）" : "已找到（" + Path.GetFileName(g) + "）") +
            "\r\n繁中文本：" + (n > 0 ? n + " 條" : "（未找到）") + (lastSave.HasValue ? "　　最後自動儲存：" + lastSave.Value.ToString("HH:mm:ss") : "") +
            "\r\n補丁狀態：" + (Core.IsInstalled() ? "已安裝到遊戲" : "未安裝");
    }

    void OpenEditor() {
        try {
            string url = EditorServer.Start();
            Process.Start(url);
            AppendLog("已在瀏覽器開啟編輯器。修改會自動儲存；編輯時請不要關閉這個視窗。");
        } catch (Exception e) { AppendLog("錯誤：" + e.Message); }
    }

    void RunTask(Action work) {
        if (busy) return; busy = true;
        foreach (var c in actionButtons) c.Enabled = false;
        UseWaitCursor = true;
        var th = new Thread(() => {
            try { work(); } catch (Exception e) { Log.W("錯誤：" + e.Message); }
            BeginInvoke((Action)(() => { busy = false; foreach (var c in actionButtons) c.Enabled = true; UseWaitCursor = false; RefreshStatus(); }));
        }) { IsBackground = true };
        th.Start();
    }

    static bool GameRunning() { return Process.GetProcessesByName("WolfNewOrder_x64").Length > 0; }

    bool BuildOnly() {
        Log.W("\r\n──── 檢查與打包 " + DateTime.Now.ToString("HH:mm:ss") + " ────");
        var p = Core.Load();
        Log.W(Core.Summary(p));
        return Core.Build(p);
    }
    void Apply() {
        if (GameRunning()) { Log.W("\r\n遊戲正在執行中，請先關閉遊戲再套用。"); return; }
        if (!BuildOnly()) return;
        Core.Install();
        Log.W("完成！現在可以開遊戲看看。");
    }
    void Release() {
        if (!BuildOnly()) return;
        Core.MakeRelease();
        Log.W("把這個 zip 給玩家即可，裡面附有「安裝說明.txt」。");
        Process.Start("explorer.exe", "/select,\"" + Paths.ReleaseZip + "\"");
    }
    void Report() {
        var p = Core.Load();
        Log.W("\r\n" + Core.Summary(p));
        Process.Start(Paths.Report);
    }
    void Restore() {
        if (GameRunning()) { AppendLog("遊戲正在執行中，請先關閉遊戲。"); return; }
        if (MessageBox.Show(this, "要移除繁中補丁、把遊戲還原成原版（英文）嗎？\n（你的翻譯檔不受影響，之後隨時可以再套用）", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        RunTask(Core.Uninstall);
    }
    void OpenFile(string path, string missingMsg) {
        if (File.Exists(path)) Process.Start(path); else AppendLog(missingMsg);
    }
}
