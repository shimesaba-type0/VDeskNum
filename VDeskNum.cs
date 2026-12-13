// VDeskNum - タスクトレイに「今何番目の仮想デスクトップか」を表示するだけのツール
// 非公開COM APIは使わず、レジストリを読むだけなので Windows Update で壊れにくい
//
// 起動の流れ:
//   - 手動で起動すると、まず設定ウィンドウを表示する。「この設定で起動」でタスクトレイに常駐する
//   - ログイン時の自動起動（--startup 付き）では、設定ウィンドウを出さずにそのまま常駐する
//   - 常駐中にもう一度 exe を起動すると、常駐中のほうが設定ウィンドウを開く
//   - 常駐中はトレイアイコンの右クリック →「設定...」でも設定ウィンドウを開ける
//
// 表示形式:
//   - 番号＋位置バー（既定）: 大きく現在の番号、その下に全体のうちどこにいるかをバーで表示
//   - 分数: 「3/8」のように文字で表示
// 設定は HKCU\Software\VDeskNum に保存される
//
// ビルド（.NET Framework 4 付属の csc で、SDK 不要）:
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs

using System;
using System.Diagnostics;
using System.Reflection;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// バージョンはここで管理する（CI がこの値を読んで成果物の名前に使い、タグとの一致も確認する）
[assembly: AssemblyTitle("VDeskNum")]
[assembly: AssemblyProduct("VDeskNum")]
[assembly: AssemblyDescription("タスクトレイに現在の仮想デスクトップ番号を表示するツール")]
[assembly: AssemblyCopyright("Copyright (c) 2026 shimesaba-type0 / MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0-beta.1")]

static class Program
{
    public static string Version
    {
        get
        {
            var attrs = typeof(Program).Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            return attrs.Length > 0 ? ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion : "";
        }
    }

    public const string StartupArg = "--startup";
    const string MutexName = "VDeskNum_SingleInstance";
    public const string ShowSettingsEventName = "VDeskNum_ShowSettings";

    [STAThread]
    static void Main(string[] args)
    {
        bool fromStartup = false;
        foreach (string a in args)
        {
            if (string.Equals(a, StartupArg, StringComparison.OrdinalIgnoreCase)) fromStartup = true;
        }

        bool createdNew;
        using (var mutex = new Mutex(true, MutexName, out createdNew))
        using (var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName))
        {
            if (!createdNew)
            {
                // すでに常駐中: 手動で起動されたときだけ、常駐中のほうに設定ウィンドウを開いてもらう
                if (!fromStartup) showSettings.Set();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Settings settings = Settings.Load();

            // 旧形式（--startup なし）の自動起動登録を新しい形に直しておく
            if (AutoStart.IsEnabled()) AutoStart.Set(true);

            if (!fromStartup)
            {
                using (var form = new SettingsForm(settings, true))
                {
                    if (form.ShowDialog() != DialogResult.OK) return; // キャンセルなら常駐せずに終了
                    settings = form.Result;
                }
            }

            showSettings.Reset(); // 設定ウィンドウ表示中に来た合図は捨てる
            Application.Run(new TrayContext(settings, showSettings));
        }
    }
}

enum DisplayMode { Bar = 0, Fraction = 1 }

// 設定（HKCU\Software\VDeskNum に保存）
class Settings
{
    const string KeyPath = @"Software\VDeskNum";

    public DisplayMode Mode = DisplayMode.Bar;
    public string FontName = "Segoe UI";
    public FontStyle FontStyle = FontStyle.Bold;
    public int SizePercent = 100; // 枠いっぱいに収まる大きさを 100% とする

    public static readonly int[] SizeChoices = { 100, 90, 80, 70, 60 };

    // 保存値を選択肢のうち一番近いものに合わせる（設定画面のコンボボックスと食い違わないように）
    static int NearestSizeChoice(int value)
    {
        int best = SizeChoices[0];
        foreach (int c in SizeChoices)
        {
            if (Math.Abs(c - value) < Math.Abs(best - value)) best = c;
        }
        return best;
    }

    public Settings Clone()
    {
        return (Settings)MemberwiseClone();
    }

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath))
            {
                if (key == null) return s;

                object mode = key.GetValue("Mode");
                if (mode is int && Enum.IsDefined(typeof(DisplayMode), (int)mode)) s.Mode = (DisplayMode)(int)mode;

                string font = key.GetValue("FontName") as string;
                if (!string.IsNullOrEmpty(font)) s.FontName = font;

                object style = key.GetValue("FontStyle");
                if (style is int) s.FontStyle = (FontStyle)(int)style & (FontStyle.Bold | FontStyle.Italic);

                object size = key.GetValue("SizePercent");
                if (size is int) s.SizePercent = NearestSizeChoice((int)size);
            }
        }
        catch
        {
            // 読めなければ既定値のまま
        }
        return s;
    }

    public void Save()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                key.SetValue("Mode", (int)Mode, RegistryValueKind.DWord);
                key.SetValue("FontName", FontName, RegistryValueKind.String);
                key.SetValue("FontStyle", (int)FontStyle, RegistryValueKind.DWord);
                key.SetValue("SizePercent", SizePercent, RegistryValueKind.DWord);
            }
        }
        catch
        {
            // 保存できなくても表示には影響しない
        }
    }
}

// ログイン時の自動起動（HKCU\...\Run にこの exe のパスを登録する。管理者権限は不要）
static class AutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // 設定アプリの「スタートアップ アプリ」でオフにされたかどうかはここに入る
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string ValueName = "VDeskNum";

    static string Command
    {
        get { return "\"" + Application.ExecutablePath + "\" " + Program.StartupArg; }
    }

    // 登録値から exe のパス部分だけを取り出す（"C:\...\VDeskNum.exe" --startup → C:\...\VDeskNum.exe）
    static string ExtractPath(string value)
    {
        string v = value.Trim();
        if (v.StartsWith("\""))
        {
            int end = v.IndexOf('"', 1);
            return end > 0 ? v.Substring(1, end - 1) : v.Trim('"');
        }
        int space = v.IndexOf(' ');
        return space > 0 ? v.Substring(0, space) : v;
    }

    public static bool IsEnabled()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                string value = key == null ? null : key.GetValue(ValueName) as string;
                if (value == null) return false;

                // exe を移動した場合は古いパスなので「オフ」扱い（オンにし直すと新しいパスで登録する）
                if (!string.Equals(ExtractPath(value), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;
            }

            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                byte[] state = key == null ? null : key.GetValue(ValueName) as byte[];
                // 先頭バイトが奇数（0x03 など）なら設定アプリで無効化されている
                if (state != null && state.Length > 0 && (state[0] & 1) == 1) return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool Set(bool enable)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enable) key.SetValue(ValueName, Command, RegistryValueKind.String);
                else key.DeleteValue(ValueName, false);
            }

            // 明示的にオンにしたときは、設定アプリ側の「無効」フラグも外す
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
            {
                if (key != null) key.DeleteValue(ValueName, false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}

// 現在の仮想デスクトップの位置をレジストリから読む
static class DesktopInfo
{
    const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    static readonly int SessionId = Process.GetCurrentProcess().SessionId;

    public static void Get(out int current, out int total)
    {
        byte[] ids = ReadBinary(ExplorerKey + @"\VirtualDesktops", "VirtualDesktopIDs");

        // 現在のデスクトップは SessionInfo 側にあることが多い。なければ VirtualDesktops 側を見る
        byte[] cur = ReadBinary(ExplorerKey + @"\SessionInfo\" + SessionId + @"\VirtualDesktops", "CurrentVirtualDesktop")
                     ?? ReadBinary(ExplorerKey + @"\VirtualDesktops", "CurrentVirtualDesktop");

        if (ids == null || ids.Length < 16)
        {
            // 仮想デスクトップを一度も作っていない環境では値自体がない → 1つだけとみなす
            current = 1;
            total = 1;
            return;
        }

        total = ids.Length / 16; // GUID 16バイトずつ並んでいる
        current = 0;
        if (cur == null || cur.Length != 16) return;

        for (int i = 0; i < total; i++)
        {
            bool match = true;
            for (int b = 0; b < 16; b++)
            {
                if (ids[i * 16 + b] != cur[b]) { match = false; break; }
            }
            if (match) { current = i + 1; return; }
        }
    }

    static byte[] ReadBinary(string path, string name)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
            {
                if (key == null) return null;
                return key.GetValue(name) as byte[];
            }
        }
        catch
        {
            return null;
        }
    }
}

// トレイアイコンの絵を描く（トレイと設定ウィンドウのプレビューで共用）
static class IconRenderer
{
    public const int Size = 32; // 高DPIでもぼやけにくいよう大きめに描いて縮小させる

    static readonly Color BgColor = Color.FromArgb(31, 35, 40);
    static readonly Color AccentColor = Color.FromArgb(46, 196, 182);
    static readonly Color DimColor = Color.FromArgb(85, 94, 100);

    public static Bitmap Render(Settings settings, int current, int total)
    {
        string number = current > 0 ? current.ToString() : "?";
        var bmp = new Bitmap(Size, Size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using (var bg = new SolidBrush(BgColor))
            using (var path = RoundedRect(new RectangleF(0.5f, 0.5f, Size - 1, Size - 1), 6f))
                g.FillPath(bg, path);

            if (settings.Mode == DisplayMode.Fraction)
            {
                DrawFittedText(g, settings, number + "/" + total, new RectangleF(2, 3, Size - 4, Size - 6));
            }
            else
            {
                DrawFittedText(g, settings, number, new RectangleF(3, 2, Size - 6, 21));
                DrawPositionBar(g, current, total, new RectangleF(4, 25, Size - 8, 4));
            }
        }
        return bmp;
    }

    // 文字の実際の輪郭を枠に収まるよう拡大縮小し、中央に描く（フォントごとの余白の差を吸収する）
    static void DrawFittedText(Graphics g, Settings settings, string text, RectangleF box)
    {
        FontFamily family;
        try { family = new FontFamily(settings.FontName); }
        catch { family = FontFamily.GenericSansSerif; }

        FontStyle style = settings.FontStyle;
        if (!family.IsStyleAvailable(style))
        {
            style = FontStyle.Regular;
            if (!family.IsStyleAvailable(style))
            {
                family.Dispose();
                family = FontFamily.GenericSansSerif;
                style = FontStyle.Bold;
            }
        }

        using (family)
        using (var path = new GraphicsPath())
        using (var sf = StringFormat.GenericTypographic)
        {
            path.AddString(text, family, (int)style, 100f, PointF.Empty, sf);
            RectangleF b = path.GetBounds();
            if (b.Width <= 0 || b.Height <= 0) return;

            float scale = Math.Min(box.Width / b.Width, box.Height / b.Height) * settings.SizePercent / 100f;

            using (var m = new Matrix())
            {
                m.Translate(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                m.Scale(scale, scale);
                m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                path.Transform(m);
            }

            using (var fg = new SolidBrush(Color.White))
                g.FillPath(fg, path);
        }
    }

    // 全体のうち今どこにいるかを示すバー。10枚までは区切り、それ以上は1本のトラックにマーカー
    static void DrawPositionBar(Graphics g, int current, int total, RectangleF area)
    {
        if (total < 1) return;

        using (var dim = new SolidBrush(DimColor))
        using (var acc = new SolidBrush(AccentColor))
        {
            if (total <= 10)
            {
                float gap = total > 6 ? 1f : 1.5f;
                float w = (area.Width - gap * (total - 1)) / total;
                for (int i = 0; i < total; i++)
                {
                    var r = new RectangleF(area.X + i * (w + gap), area.Y, w, area.Height);
                    g.FillRectangle(i == current - 1 ? acc : dim, r);
                }
            }
            else
            {
                g.FillRectangle(dim, area);
                if (current < 1) return;
                float w = Math.Max(3f, area.Width / total);
                float x = area.X + (area.Width - w) * (current - 1) / (total - 1);
                g.FillRectangle(acc, new RectangleF(x, area.Y, w, area.Height));
            }
        }
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// 設定ウィンドウ
class SettingsForm : Form
{
    readonly Settings working;
    readonly RadioButton rbBar, rbFraction;
    readonly Label lblFont;
    readonly ComboBox cbSize;
    readonly CheckBox chkAutoStart;
    readonly Panel preview;
    readonly System.Windows.Forms.Timer previewTimer;
    readonly Font uiFont;
    Icon windowIcon;
    Bitmap previewBitmap;
    int lastCurrent = -1, lastTotal = -1;

    public Settings Result { get { return working.Clone(); } }

    public SettingsForm(Settings current, bool initial)
    {
        working = current.Clone();

        Text = "VDeskNum v" + Program.Version + " の設定";
        uiFont = SystemFonts.MessageBoxFont;
        Font = uiFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        ClientSize = new Size(440, 300);
        try { windowIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon = windowIcon; } catch { }

        // プレビュー（実際の 32px アイコンを 3 倍に拡大して表示）
        var lblPreview = new Label { Text = "プレビュー", Location = new Point(16, 14), AutoSize = true };
        preview = new Panel { Location = new Point(16, 36), Size = new Size(108, 108), BackColor = Color.FromArgb(32, 32, 32) };
        preview.Paint += PreviewPaint;
        var lblPreviewNote = new Label
        {
            Text = "今のデスクトップの\n位置で表示しています",
            Location = new Point(16, 150),
            AutoSize = true,
            ForeColor = SystemColors.GrayText
        };

        int x = 150;

        var grpMode = new GroupBox { Text = "表示形式", Location = new Point(x, 10), Size = new Size(274, 72) };
        rbBar = new RadioButton { Text = "番号＋位置バー", Location = new Point(12, 22), AutoSize = true };
        rbFraction = new RadioButton { Text = "分数（3/8）", Location = new Point(12, 44), AutoSize = true };
        rbBar.Checked = working.Mode == DisplayMode.Bar;
        rbFraction.Checked = working.Mode == DisplayMode.Fraction;
        rbBar.CheckedChanged += delegate { if (rbBar.Checked) { working.Mode = DisplayMode.Bar; RefreshPreview(true); } };
        rbFraction.CheckedChanged += delegate { if (rbFraction.Checked) { working.Mode = DisplayMode.Fraction; RefreshPreview(true); } };
        grpMode.Controls.Add(rbBar);
        grpMode.Controls.Add(rbFraction);

        var lblFontCaption = new Label { Text = "フォント", Location = new Point(x, 96), AutoSize = true };
        lblFont = new Label { Location = new Point(x + 70, 96), Size = new Size(120, 20), AutoEllipsis = true };
        var btnFont = new Button { Text = "変更...", Location = new Point(x + 194, 91), Size = new Size(80, 26) };
        btnFont.Click += delegate { ChooseFont(); };

        var lblSize = new Label { Text = "文字サイズ", Location = new Point(x, 132), AutoSize = true };
        cbSize = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(x + 70, 128), Size = new Size(80, 24) };
        foreach (int p in Settings.SizeChoices) cbSize.Items.Add(p + "%");
        int sizeIndex = Array.IndexOf(Settings.SizeChoices, working.SizePercent);
        cbSize.SelectedIndex = sizeIndex >= 0 ? sizeIndex : 0;
        cbSize.SelectedIndexChanged += delegate
        {
            working.SizePercent = Settings.SizeChoices[cbSize.SelectedIndex];
            RefreshPreview(true);
        };

        chkAutoStart = new CheckBox
        {
            Text = "ログイン時に自動起動する（設定画面は出さずに常駐します）",
            Location = new Point(16, 200),
            AutoSize = true,
            Checked = AutoStart.IsEnabled()
        };

        var btnOk = new Button
        {
            Text = initial ? "この設定で起動" : "OK",
            Location = new Point(initial ? 196 : 236, 252),
            Size = new Size(initial ? 130 : 90, 30),
            DialogResult = DialogResult.OK
        };
        var btnCancel = new Button
        {
            Text = initial ? "起動しない" : "キャンセル",
            Location = new Point(334, 252),
            Size = new Size(90, 30),
            DialogResult = DialogResult.Cancel
        };
        AcceptButton = btnOk;
        CancelButton = btnCancel;

        Controls.AddRange(new Control[] {
            lblPreview, preview, lblPreviewNote, grpMode,
            lblFontCaption, lblFont, btnFont, lblSize, cbSize,
            chkAutoStart, btnOk, btnCancel
        });

        UpdateFontLabel();

        // プレビューは今いるデスクトップの位置で描き、切り替えにも追従する
        previewTimer = new System.Windows.Forms.Timer { Interval = 300 };
        previewTimer.Tick += delegate { RefreshPreview(false); };
        RefreshPreview(true);
        previewTimer.Start();

        FormClosing += OnFormClosing;

        // 常駐中のプロセスから開いたときに、他のウィンドウの裏に隠れないようにする
        Shown += delegate
        {
            TopMost = true;
            Activate();
            TopMost = false;
        };
    }

    void OnFormClosing(object sender, FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK) return;

        working.Save();
        bool wantAuto = chkAutoStart.Checked;
        // オフのときは、古いパスで残っている登録も含めて必ず消す
        if ((!wantAuto || !AutoStart.IsEnabled()) && !AutoStart.Set(wantAuto))
        {
            MessageBox.Show(this, "自動起動の設定を変更できませんでした。", "VDeskNum",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            previewTimer.Dispose();
            if (previewBitmap != null) previewBitmap.Dispose();
            if (windowIcon != null) windowIcon.Dispose();
            uiFont.Dispose();
        }
        base.Dispose(disposing);
    }

    void UpdateFontLabel()
    {
        string style = "";
        if ((working.FontStyle & FontStyle.Bold) != 0) style += " 太字";
        if ((working.FontStyle & FontStyle.Italic) != 0) style += " 斜体";
        lblFont.Text = working.FontName + style;
    }

    void ChooseFont()
    {
        using (var dlg = new FontDialog())
        {
            dlg.ShowEffects = false;
            dlg.AllowVerticalFonts = false;
            dlg.FontMustExist = true;
            try { dlg.Font = new Font(working.FontName, 12f, working.FontStyle); } catch { }

            try
            {
                // TrueType 以外のフォントを選ぶと例外になることがある
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                // ダイアログのポイント数は使わない（大きさは「文字サイズ」で決める）
                working.FontName = dlg.Font.FontFamily.Name;
                working.FontStyle = dlg.Font.Style & (FontStyle.Bold | FontStyle.Italic);
            }
            catch
            {
                MessageBox.Show(this, "このフォントは使用できません。別のフォントを選んでください。", "VDeskNum",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        UpdateFontLabel();
        RefreshPreview(true);
    }

    void RefreshPreview(bool force)
    {
        int current, total;
        DesktopInfo.Get(out current, out total);
        if (!force && current == lastCurrent && total == lastTotal) return;
        lastCurrent = current;
        lastTotal = total;

        try
        {
            Bitmap next = IconRenderer.Render(working, current, total);
            if (previewBitmap != null) previewBitmap.Dispose();
            previewBitmap = next;
        }
        catch
        {
            // プレビューが描けなくても設定はできる
        }
        preview.Invalidate();
    }

    void PreviewPaint(object sender, PaintEventArgs e)
    {
        if (previewBitmap == null) return;
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        int s = IconRenderer.Size * 3;
        int ox = (preview.ClientSize.Width - s) / 2;
        int oy = (preview.ClientSize.Height - s) / 2;
        e.Graphics.DrawImage(previewBitmap, new Rectangle(ox, oy, s, s));
    }
}

class TrayContext : ApplicationContext
{
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer;
    readonly Control invoker; // 別スレッドから UI スレッドに処理を渡すための見えないコントロール
    readonly EventWaitHandle showSettingsSignal;
    Settings settings;
    SettingsForm openForm;

    string lastState = "";
    IntPtr lastHIcon = IntPtr.Zero;
    volatile bool exiting;

    public TrayContext(Settings initialSettings, EventWaitHandle showSettings)
    {
        settings = initialSettings;
        showSettingsSignal = showSettings;

        invoker = new Control();
        IntPtr unused = invoker.Handle; // UI スレッド上でウィンドウハンドルを確実に作っておく（BeginInvoke に必要）

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("設定...", null, delegate { ShowSettings(); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("終了", null, delegate { ExitApp(); }));

        tray = new NotifyIcon();
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowSettings(); };

        Refresh();
        tray.Visible = true;

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 300; // ms。切り替え後この程度で反映される
        timer.Tick += delegate { Refresh(); };
        timer.Start();

        // 2つ目の exe が起動されたら設定ウィンドウを開く
        var listener = new Thread(ListenForShowSettings);
        listener.IsBackground = true;
        listener.Start();
    }

    void ListenForShowSettings()
    {
        while (!exiting)
        {
            try
            {
                if (!showSettingsSignal.WaitOne(1000)) continue;
                if (exiting) return;
                invoker.BeginInvoke(new MethodInvoker(ShowSettings));
            }
            catch
            {
                return; // ハンドルが閉じられた（終了中）
            }
        }
    }

    void ShowSettings()
    {
        if (openForm != null)
        {
            // すでに開いていれば前面に出すだけ
            if (openForm.WindowState == FormWindowState.Minimized) openForm.WindowState = FormWindowState.Normal;
            openForm.Activate();
            return;
        }

        using (openForm = new SettingsForm(settings, false))
        {
            if (openForm.ShowDialog() == DialogResult.OK)
            {
                settings = openForm.Result;
                lastState = ""; // 次の Refresh で必ず描き直す
                Refresh();
            }
        }
        openForm = null;
    }

    void Refresh()
    {
        int current, total;
        DesktopInfo.Get(out current, out total);

        string state = current + "/" + total;
        if (state == lastState) return; // 変化がなければ何もしない

        try
        {
            SetIcon(current, total);
            lastState = state; // 描画に成功したときだけ記録（失敗したら次の Tick で再試行）
        }
        catch
        {
            return;
        }
        tray.Text = "仮想デスクトップ " + (current > 0 ? current.ToString() : "?") + " / " + total;
    }

    void SetIcon(int current, int total)
    {
        using (Bitmap bmp = IconRenderer.Render(settings, current, total))
        {
            IntPtr hIcon = bmp.GetHicon();
            Icon old = tray.Icon;
            tray.Icon = Icon.FromHandle(hIcon);
            if (old != null) old.Dispose();
            if (lastHIcon != IntPtr.Zero) DestroyIcon(lastHIcon); // ハンドルリーク防止
            lastHIcon = hIcon;
        }
    }

    void ExitApp()
    {
        exiting = true;
        if (openForm != null) openForm.Close();
        timer.Stop();
        tray.Visible = false;
        tray.Dispose();
        if (lastHIcon != IntPtr.Zero) DestroyIcon(lastHIcon);
        invoker.Dispose();
        Application.Exit();
    }
}
