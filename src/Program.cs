using System.Diagnostics;
using System.Drawing;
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
        icon = new NotifyIcon { Icon = SystemIcons.Application, Text = "Wallpaper Curator", Visible = true, ContextMenuStrip = menu };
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
            if (Settings.Load(Settings.SettingsPath, new Settings()).AutoSet && !Engine.SetWallpaper(saved.FilePath))
            {
                Notify($"Saved {saved.Title}, but Windows could not set the wallpaper.");
                return;
            }
            Notify($"Saved {saved.Title}");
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
        var settings = Settings.Load(Settings.SettingsPath, new Settings());
        using var form = new Form { Text = "Settings", Width = 360, Height = 325, StartPosition = FormStartPosition.CenterScreen };
        var auto = new CheckBox { Left = 12, Top = 15, Width = 320, Text = "Set wallpaper after downloading", Checked = settings.AutoSet };
        var categories = new CheckedListBox { Left = 12, Top = 55, Width = 310, Height = 155, CheckOnClick = true };
        foreach (string cat in new[] { "General", "Space", "Featured" }) categories.Items.Add(cat, settings.Categories.Contains(cat));
        var save = new Button { Left = 235, Top = 225, Width = 85, Text = "Save", DialogResult = DialogResult.OK };
        form.Controls.AddRange([auto, categories, save]);
        form.AcceptButton = save;
        if (form.ShowDialog() != DialogResult.OK) return;
        settings.AutoSet = auto.Checked;
        settings.Categories = categories.CheckedItems.Cast<string>().ToList();
        settings.Save();
    }
    protected override void ExitThreadCore()
    {
        icon.Visible = false;
        icon.Dispose();
        engine.Dispose();
        base.ExitThreadCore();
    }
}
