// VDeskNum - タスクトレイに「今何番目の仮想デスクトップか」を表示するだけのツール
// 非公開COM APIは使わず、レジストリを読むだけなので Windows Update で壊れにくい
//
// ビルド（.NET Framework 4 付属の csc で、SDK 不要）:
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /codepage:65001 /out:VDeskNum.exe VDeskNum.cs

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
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
            Application.Run(new TrayContext());
        }
    }
}

class TrayContext : ApplicationContext
{
    const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer;
    readonly int sessionId;
    string lastState = "";
    IntPtr lastHIcon = IntPtr.Zero;

    public TrayContext()
    {
        sessionId = Process.GetCurrentProcess().SessionId;

        var menu = new ContextMenuStrip();
        menu.Items.Add("終了", null, delegate { ExitApp(); });

        tray = new NotifyIcon();
        tray.ContextMenuStrip = menu;

        Refresh();
        tray.Visible = true;

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 300; // ms。切り替え後この程度で反映される
        timer.Tick += delegate { Refresh(); };
        timer.Start();
    }

    void Refresh()
    {
        int current, total;
        GetDesktopPosition(out current, out total);

        string state = current + "/" + total;
        if (state == lastState) return; // 変化がなければ何もしない
        lastState = state;

        SetIcon(current > 0 ? current.ToString() : "?");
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

    void SetIcon(string text)
    {
        const int size = 32; // 高DPIでもぼやけにくいよう大きめに描いて縮小させる
        using (var bmp = new Bitmap(size, size))
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            using (var bg = new SolidBrush(Color.FromArgb(40, 40, 40)))
                g.FillRectangle(bg, 1, 1, size - 2, size - 2);

            float fontSize = text.Length == 1 ? 22f : 15f;
            using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fg = new SolidBrush(Color.White))
            using (var sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, font, fg, new RectangleF(0, 1, size, size), sf);
            }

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
        timer.Stop();
        tray.Visible = false;
        tray.Dispose();
        if (lastHIcon != IntPtr.Zero) DestroyIcon(lastHIcon);
        Application.Exit();
    }
}
