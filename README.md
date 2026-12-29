# Wallpaper Curator

A compact Windows notification-area app for collecting high-resolution wallpapers from Wallhaven, NASA APOD, and Wikimedia Commons. This project includes the .NET 10 app and a parallel Python implementation.

See the [Wallpaper Curator User Manual](docs/WallpaperCurator-User-Manual.pdf) for installation, tray controls, downloads, settings, and troubleshooting.

## Python version
The `python_app` folder contains a parallel Python implementation of the tray app and shares the same `%LOCALAPPDATA%\WallpaperCurator` settings, history, and image folder.

1. Install Python 3.10 or later.
2. From the project root, run `python -m pip install -r requirements-python.txt`.
3. Launch the tray app with `python python_app\wallpaper_curator.py`.
4. Use `python python_app\wallpaper_curator.py --once` to download without opening the tray; add `--set-wallpaper` to apply it without a preview.

The Python tray version requires Windows, Tk support in the Python installation, Pillow, and pystray. One-shot mode is suitable for Task Scheduler and logs errors to `%LOCALAPPDATA%\WallpaperCurator\errors.log`.

## Quick start
1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
2. From the project root run `dotnet run` to launch the tray app.
3. Right-click the tray icon and choose **Download now** to preview an image, review its source credit, then set it or skip it.
4. To download once without the tray: `dotnet run -- --once`. Add `--set-wallpaper` to apply the result without opening the preview.

Saved images and JSON history/settings are under `%LOCALAPPDATA%\WallpaperCurator`.
One-shot failures are logged to `%LOCALAPPDATA%\WallpaperCurator\errors.log` and return a nonzero exit code.

## GitHub release
1. Upload this entire folder's **contents** to the root of your GitHub repository, including the hidden `.github` folder.
2. Open **Actions > Windows unsigned release > Run workflow** to test the build without creating a release.
3. When it passes, push a tag like `v1.0.0` to publish an unsigned installer with generated release notes and a checksum.
4. Keep the tag in sync with `AppVersion` in `installer/WallpaperCurator.iss`.

## Limitations
- The app builds and runs on Windows; the release workflow and installer still need a release-build test.
- NASA APOD does not expose image dimensions; actual dimensions are verified after download. The program accepts JPEG and PNG images and does not upscale images.
- Wallhaven uses its monthly toplist. NASA uses editorially chosen daily images. Wikimedia uses featured images. These are different selection signals, not a universal popularity metric.
- The available categories are Eye Candy (Wallhaven's monthly toplist), Space (NASA APOD), and Featured (Wikimedia Commons). Eye Candy is selected by default.
- Daily automatic downloads require Windows Task Scheduler; startup-at-sign-in launches the tray only.
- The installer is **unsigned**. No signing files or certificates are included.
- Respect source licensing and attribution requirements before redistributing downloaded images.

## Visual Studio Code (recommended)
1. On Windows, install [VS Code](https://code.visualstudio.com/), the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), and Git.
2. Open `WallpaperCurator.code-workspace` in VS Code. Install the recommended **C# Dev Kit** and **C#** extensions when prompted.
3. Use **Terminal > Run Build Task** (`Ctrl+Shift+B`) to build.
4. Press **F5** to debug the tray application, or **Terminal > Run Task > run tray app**.
5. Use **Terminal > Run Task > download once** to fetch an image without launching the tray.

### Push to GitHub from VS Code (no GitHub Desktop)
Open the integrated terminal in this folder. If your repository is empty, run:

```powershell
git init
git branch -M main
git add .
git commit -m "Initial Wallpaper Curator project"
git remote add origin https://github.com/tyevs777/wallpaperCurator.git
git push -u origin main
```

If the GitHub repository already has commits, **clone it first** using VS Code's **Git: Clone** command, then copy these project files into the cloned folder, commit and push through VS Code Source Control. Do not force-push over existing history.

Then visit **Actions > Windows unsigned release > Run workflow** on GitHub to build the unsigned installer.
