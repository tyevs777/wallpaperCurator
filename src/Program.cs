using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WallpaperCurator;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--once"))
        {
            using var engine = new Engine();
            try
            {
                var saved = engine.DownloadAsync(CancellationToken.None).GetAwaiter().GetResult();
                if (saved is null) return;
                if (args.Contains("--set-wallpaper") && !Engine.SetWallpaper(saved.FilePath))
                {
                    Settings.LogError("One-shot wallpaper setting failed",
                        new InvalidOperationException($"Saved {saved.Title}, but Windows could not set the wallpaper."));
                    Environment.ExitCode = 1;
                }
            }
            catch (Exception ex)
            {
                Settings.LogError("One-shot operation failed", ex);
                Environment.ExitCode = 1;
            }
            return;
        }
        Application.Run(new TrayContext());
    }
}

internal sealed class TrayContext : ApplicationContext
{
    private readonly Engine engine = new();
    private readonly NotifyIcon icon;
    private readonly Icon trayIcon;
    private readonly ToolStripMenuItem download = new("Download now");
    private bool busy;
    private int position;

    public TrayContext()
    {
        var menu = new ContextMenuStrip();
        download.Click += async (_, _) => await DownloadAsync();
        menu.Items.Add(download);
        menu.Items.Add("Set latest", null, (_, _) => SetHistory(0));
        menu.Items.Add("Previous", null, (_, _) => SetHistory(position + 1));
        menu.Items.Add("Next", null, (_, _) => SetHistory(position - 1));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings", null, (_, _) => ShowSettings());
        menu.Items.Add("History", null, (_, _) => ShowHistory());
        menu.Items.Add("Open images folder", null, (_, _) => OpenImages());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        trayIcon = CreateTrayIcon();
        icon = new NotifyIcon { Icon = trayIcon, Text = "Wallpaper Curator", Visible = true, ContextMenuStrip = menu };
        icon.DoubleClick += (_, _) => OpenImages();
    }
    private async Task DownloadAsync()
    {
        if (busy) return;
        busy = true;
        download.Enabled = false;
        try
        {
            var saved = await engine.DownloadAsync(CancellationToken.None);
            if (saved is null) { Notify("No eligible new wallpaper found."); return; }
            position = 0;
            using var preview = new WallpaperPreviewForm(saved);
            if (preview.ShowDialog() != DialogResult.OK)
            {
                Notify($"Saved {saved.Title}; not applied.");
                return;
            }
            Notify(Engine.SetWallpaper(saved.FilePath)
                ? $"Set {saved.Title}"
                : $"Saved {saved.Title}, but Windows could not set the wallpaper.");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Wallpaper Curator"); }
        finally { busy = false; download.Enabled = true; }
    }
    private void Notify(string text)
    {
        icon.BalloonTipTitle = "Wallpaper Curator";
        icon.BalloonTipText = text.Length > 200 ? text[..200] : text;
        icon.ShowBalloonTip(3500);
    }
    private void SetHistory(int index)
    {
        var list = Engine.History().OrderByDescending(x => x.SavedAt).ToList();
        if (list.Count == 0) { Notify("No downloads yet."); return; }
        position = Math.Clamp(index, 0, list.Count - 1);
        Notify(Engine.SetWallpaper(list[position].FilePath)
            ? list[position].Title
            : "Could not set wallpaper. The image may be missing or Windows rejected it.");
    }
    private static void OpenImages()
    {
        string folder = Path.Combine(Settings.Root, "Images");
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }
    private static void ShowHistory()
    {
        var lines = Engine.History().OrderByDescending(x => x.SavedAt).Take(100)
            .Select(x => $"{x.SavedAt:yyyy-MM-dd} | {x.Category} | {x.Title} | {x.Source}");
        using var form = new Form { Text = "Download history", Width = 760, Height = 420 };
        form.Controls.Add(new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill, Text = string.Join(Environment.NewLine, lines) });
        form.ShowDialog();
    }
    private static void ShowSettings()
    {
        var settings = Settings.LoadSettings();
        using var form = new Form { Text = "Settings", Width = 360, Height = 250, StartPosition = FormStartPosition.CenterScreen };
        var categories = new CheckedListBox { Left = 12, Top = 15, Width = 310, Height = 155, CheckOnClick = true };
        foreach (string cat in new[] { "Eye Candy", "Space", "Featured" }) categories.Items.Add(cat, settings.Categories.Contains(cat));
        var save = new Button { Left = 235, Top = 190, Width = 85, Text = "Save", DialogResult = DialogResult.OK };
        form.Controls.AddRange([categories, save]);
        form.AcceptButton = save;
        if (form.ShowDialog() != DialogResult.OK) return;
        settings.Categories = categories.CheckedItems.Cast<string>().ToList();
        settings.Save();
    }
    protected override void ExitThreadCore()
    {
        icon.Visible = false;
        icon.Dispose();
        trayIcon.Dispose();
        engine.Dispose();
        base.ExitThreadCore();
    }

    private static Icon CreateTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(1, 1, 30, 30);
            using var frame = RoundedRectangle(bounds, 7);
            graphics.SetClip(frame);

            using (var sky = new LinearGradientBrush(bounds, Color.FromArgb(31, 48, 79),
                Color.FromArgb(105, 188, 207), LinearGradientMode.Vertical))
                graphics.FillRectangle(sky, bounds);

            using (var sun = new SolidBrush(Color.FromArgb(255, 219, 130)))
                graphics.FillEllipse(sun, 20, 6, 7, 7);

            using (var distantMountains = new SolidBrush(Color.FromArgb(89, 164, 160)))
                graphics.FillPolygon(distantMountains,
                [
                    new Point(1, 23), new Point(9, 13), new Point(16, 22),
                    new Point(23, 11), new Point(31, 23), new Point(31, 31), new Point(1, 31)
                ]);

            using (var snow = new SolidBrush(Color.FromArgb(225, 242, 233)))
                graphics.FillPolygon(snow,
                [
                    new Point(23, 11), new Point(19, 16), new Point(22, 15),
                    new Point(24, 17), new Point(27, 16)
                ]);

            using (var foregroundMountains = new SolidBrush(Color.FromArgb(29, 66, 84)))
                graphics.FillPolygon(foregroundMountains,
                [
                    new Point(1, 26), new Point(9, 19), new Point(15, 25),
                    new Point(22, 17), new Point(31, 25), new Point(31, 31), new Point(1, 31)
                ]);

            graphics.ResetClip();
            using var outline = new Pen(Color.FromArgb(190, 205, 233), 1);
            graphics.DrawPath(outline, frame);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var source = Icon.FromHandle(handle);
            return (Icon)source.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

internal sealed class WallpaperPreviewForm : Form
{
    public WallpaperPreviewForm(SavedImage saved)
    {
        Text = "Wallpaper preview";
        ClientSize = new Size(820, 620);
        MinimumSize = new Size(640, 480);
        StartPosition = FormStartPosition.CenterScreen;

        var image = Image.FromFile(saved.FilePath);
        var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = image, BackColor = Color.FromArgb(24, 32, 42) };
        string attribution = string.IsNullOrWhiteSpace(saved.Attribution)
            ? "Creator credit is not available; see the source page."
            : saved.Attribution;
        var details = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = $"{saved.Title}{Environment.NewLine}{saved.Source} | {image.Width} × {image.Height}{Environment.NewLine}Credit: {attribution}"
        };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var set = new Button { Text = "Set wallpaper", AutoSize = true, DialogResult = DialogResult.OK };
        var skip = new Button { Text = "Skip", AutoSize = true, DialogResult = DialogResult.Cancel };
        var source = new LinkLabel { Text = "Open source page", AutoSize = true, Margin = new Padding(0, 8, 12, 0) };
        if (Uri.TryCreate(saved.PageUrl, UriKind.Absolute, out var page) && page.Scheme == Uri.UriSchemeHttps)
        {
            source.LinkClicked += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Wallpaper Curator"); }
            };
        }
        else source.Enabled = false;

        actions.Controls.Add(set);
        actions.Controls.Add(skip);
        actions.Controls.Add(source);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.Controls.Add(picture, 0, 0);
        layout.Controls.Add(details, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);
        AcceptButton = set;
        CancelButton = skip;
        FormClosed += (_, _) => image.Dispose();
    }
}
