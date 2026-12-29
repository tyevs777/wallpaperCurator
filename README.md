# Wallpaper Curator

A compact Windows notification-area app for collecting high-resolution wallpapers from Wallhaven, NASA APOD, and Wikimedia Commons. This project includes the .NET 10 app and a parallel Python implementation.

Manuals: [C# edition](docs/WallpaperCurator-CSharp-Manual.pdf) and [Python edition](docs/WallpaperCurator-Python-Manual.pdf).

## Python version
The `python_app` folder contains **Wallpaper Curator Python**, a parallel Python implementation of the tray app. Its tray name is distinct, but it shares the same `%LOCALAPPDATA%\WallpaperCurator` settings, history, and image folder.

Download the standalone **Wallpaper Curator Python** installer from GitHub Releases. It bundles Python and its dependencies; Python does not need to be installed separately.

To run from source, install Python 3.10 or later with Tk support, then run `python -m pip install -r requirements-python.txt` and `python python_app\wallpaper_curator.py` from the project root. Use `python python_app\wallpaper_curator.py --once` for a scheduled download; add `--set-wallpaper` to apply it without a preview.

## Quick start
1. For normal use, install the self-contained C# installer from GitHub Releases; the .NET runtime is included.
2. To run from source, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run `dotnet run` from the project root.
3. Right-click the tray icon and choose **Download now** to preview an image, review its source credit, then set it or skip it.
4. To download once without the tray: `dotnet run -- --once`. Add `--set-wallpaper` to apply the result without opening the preview.

Saved images and JSON history/settings are under `%LOCALAPPDATA%\WallpaperCurator`.
One-shot failures are logged to `%LOCALAPPDATA%\WallpaperCurator\errors.log` and return a nonzero exit code.

## GitHub release
1. The **Windows unsigned release** workflow builds separate self-contained C# and Python installers.
2. Open **Actions > Windows unsigned release > Run workflow** to test both installers without creating a release.
3. When it passes, push a tag like `v1.0.0` to publish both unsigned installers with generated release notes and checksums.
4. Keep the tag in sync with `AppVersion` in both installer scripts.

The output files are `dist\WallpaperCurator-CSharp-Setup-<version>-win-x64.exe` and `dist\WallpaperCurator-Python-Setup-<version>-win-x64.exe`. The Python installer bundles its runtime and dependencies; the C# installer is self-contained.

To build locally, install Inno Setup 6, run `dotnet publish .\WallpaperCurator.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish`, install Python packaging dependencies with `python -m pip install -r requirements-python-packaging.txt`, then package with PyInstaller and compile both scripts in `installer\` using `ISCC.exe`.

## Limitations
- The app builds and runs on Windows; the release workflow and installer still need a release-build test.
- NASA APOD does not expose image dimensions; actual dimensions are verified after download. The program accepts JPEG and PNG images and does not upscale images.
- Wallhaven uses its monthly toplist. NASA uses editorially chosen daily images. Wikimedia uses featured images. These are different selection signals, not a universal popularity metric.
- The available categories are Eye Candy (Wallhaven's monthly toplist), Space (NASA APOD), and Featured (Wikimedia Commons). Eye Candy is selected by default.
- Daily automatic downloads require Windows Task Scheduler; startup-at-sign-in launches the tray only.
- Both installers are **unsigned**. No signing files or certificates are included.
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
