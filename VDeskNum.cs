// VDeskNum - タスクトレイに「今何番目の仮想デスクトップか」を表示するだけのツール
// 非公開COM APIは使わず、レジストリを読むだけなので Windows Update で壊れにくい
//
// 表示形式:
//   - 番号＋位置バー（既定）: 大きく現在の番号、その下に全体のうちどこにいるかをバーで表示
//   - 分数: 「3/8」のように文字で表示
// フォントと文字サイズはトレイアイコンの右クリックメニューから変更でき、
// 設定は HKCU\Software\VDeskNum に保存される
//
// ビルド（.NET Framework 4 付属の csc で、SDK 不要）:
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main()
    {
        bool createdNew;
        using (var mutex = new Mutex(true, "VDeskNum_SingleInstance", out createdNew))
        {
            if (!createdNew) return; // 二重起動防止
            Application.EnableVisualStyles();
            Application.Run(new TrayContext());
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
                if (size is int && (int)size >= 30 && (int)size <= 100) s.SizePercent = (int)size;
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
        get { return "\"" + Application.ExecutablePath + "\""; }
    }

    public static bool IsEnabled()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                string value = key == null ? null : key.GetValue(ValueName) as string;
                if (value == null) return false;

                // exe を移動した場合は古いパスなので「オフ」扱い（クリックすると新しいパスで登録し直す）
                string path = value.Trim().Trim('"');
                if (!string.Equals(path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return false;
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

            // メニューから明示的にオンにしたときは、設定アプリ側の「無効」フラグも外す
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

class TrayContext : ApplicationContext
{
    const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    const int IconSize = 32; // 高DPIでもぼやけにくいよう大きめに描いて縮小させる

    static readonly Color BgColor = Color.FromArgb(31, 35, 40);
    static readonly Color AccentColor = Color.FromArgb(46, 196, 182);
    static readonly Color DimColor = Color.FromArgb(85, 94, 100);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer;
    readonly int sessionId;
    readonly Settings settings;

    ToolStripMenuItem modeBarItem, modeFractionItem, sizeMenu, autoStartItem;
    string lastState = "";
    IntPtr lastHIcon = IntPtr.Zero;

    public TrayContext()
    {
        sessionId = Process.GetCurrentProcess().SessionId;
        settings = Settings.Load();

        tray = new NotifyIcon();
        tray.ContextMenuStrip = BuildMenu();

        Refresh();
        tray.Visible = true;

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 300; // ms。切り替え後この程度で反映される
        timer.Tick += delegate { Refresh(); };
        timer.Start();
    }

    // ---- メニュー ----

    ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        var modeMenu = new ToolStripMenuItem("表示形式");
        modeBarItem = new ToolStripMenuItem("番号＋位置バー", null, delegate { SetMode(DisplayMode.Bar); });
        modeFractionItem = new ToolStripMenuItem("分数（3/8）", null, delegate { SetMode(DisplayMode.Fraction); });
        modeMenu.DropDownItems.Add(modeBarItem);
        modeMenu.DropDownItems.Add(modeFractionItem);
        menu.Items.Add(modeMenu);

        menu.Items.Add(new ToolStripMenuItem("フォント...", null, delegate { ChooseFont(); }));

        sizeMenu = new ToolStripMenuItem("文字サイズ");
        foreach (int p in Settings.SizeChoices)
        {
            int percent = p; // クロージャ用にコピー
            var item = new ToolStripMenuItem(percent + "%", null, delegate { SetSize(percent); });
            item.Tag = percent;
            sizeMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(sizeMenu);

        menu.Items.Add(new ToolStripSeparator());
        autoStartItem = new ToolStripMenuItem("ログイン時に自動起動", null, delegate { ToggleAutoStart(); });
        menu.Items.Add(autoStartItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("終了", null, delegate { ExitApp(); }));

        UpdateMenuChecks();
        return menu;
    }

    void UpdateMenuChecks()
    {
        autoStartItem.Checked = AutoStart.IsEnabled();
        modeBarItem.Checked = settings.Mode == DisplayMode.Bar;
        modeFractionItem.Checked = settings.Mode == DisplayMode.Fraction;
        foreach (ToolStripItem item in sizeMenu.DropDownItems)
        {
            var mi = item as ToolStripMenuItem;
            if (mi != null) mi.Checked = (int)mi.Tag == settings.SizePercent;
        }
    }

    void ToggleAutoStart()
    {
        if (!AutoStart.Set(!AutoStart.IsEnabled()))
        {
            MessageBox.Show("自動起動の設定を変更できませんでした。", "VDeskNum",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        UpdateMenuChecks();
    }

    void SetMode(DisplayMode mode)
    {
        settings.Mode = mode;
        ApplySettings();
    }

    void SetSize(int percent)
    {
        settings.SizePercent = percent;
        ApplySettings();
    }

    void ChooseFont()
    {
        using (var dlg = new FontDialog())
        {
            dlg.ShowEffects = false;
            dlg.AllowVerticalFonts = false;
            dlg.FontMustExist = true;
            try { dlg.Font = new Font(settings.FontName, 12f, settings.FontStyle); } catch { }

            try
            {
                // TrueType 以外のフォントを選ぶと例外になることがあるので握りつぶす
                if (dlg.ShowDialog() != DialogResult.OK) return;

                // ダイアログのポイント数は使わない（大きさは「文字サイズ」で決める）
                settings.FontName = dlg.Font.FontFamily.Name;
                settings.FontStyle = dlg.Font.Style & (FontStyle.Bold | FontStyle.Italic);
            }
            catch
            {
                MessageBox.Show("このフォントは使用できません。別のフォントを選んでください。", "VDeskNum",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ApplySettings();
        }
    }

    void ApplySettings()
    {
        settings.Save();
        UpdateMenuChecks();
        lastState = ""; // 次の Refresh で必ず描き直す
        Refresh();
    }

    // ---- 状態取得 ----

    void Refresh()
    {
        int current, total;
        GetDesktopPosition(out current, out total);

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

    void GetDesktopPosition(out int current, out int total)
    {
        byte[] ids = ReadBinary(ExplorerKey + @"\VirtualDesktops", "VirtualDesktopIDs");

        // 現在のデスクトップは SessionInfo 側にあることが多い。なければ VirtualDesktops 側を見る
        byte[] cur = ReadBinary(ExplorerKey + @"\SessionInfo\" + sessionId + @"\VirtualDesktops", "CurrentVirtualDesktop")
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

    // ---- 描画 ----

    void SetIcon(int current, int total)
    {
        string number = current > 0 ? current.ToString() : "?";

        using (var bmp = new Bitmap(IconSize, IconSize))
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using (var bg = new SolidBrush(BgColor))
            using (var path = RoundedRect(new RectangleF(0.5f, 0.5f, IconSize - 1, IconSize - 1), 6f))
                g.FillPath(bg, path);

            if (settings.Mode == DisplayMode.Fraction)
            {
                DrawFittedText(g, number + "/" + total, new RectangleF(2, 3, IconSize - 4, IconSize - 6));
            }
            else
            {
                DrawFittedText(g, number, new RectangleF(3, 2, IconSize - 6, 21));
                DrawPositionBar(g, current, total, new RectangleF(4, 25, IconSize - 8, 4));
            }

            IntPtr hIcon = bmp.GetHicon();
            Icon old = tray.Icon;
            tray.Icon = Icon.FromHandle(hIcon);
            if (old != null) old.Dispose();
            if (lastHIcon != IntPtr.Zero) DestroyIcon(lastHIcon); // ハンドルリーク防止
            lastHIcon = hIcon;
        }
    }

    // 文字の実際の輪郭を枠に収まるよう拡大縮小し、中央に描く（フォントごとの余白の差を吸収する）
    void DrawFittedText(Graphics g, string text, RectangleF box)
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

    void ExitApp()
    {
        timer.Stop();
        tray.Visible = false;
        tray.Dispose();
        if (lastHIcon != IntPtr.Zero) DestroyIcon(lastHIcon);
        Application.Exit();
    }
}
