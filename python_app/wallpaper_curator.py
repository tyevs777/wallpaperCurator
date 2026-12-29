from __future__ import annotations

import argparse
import ctypes
import html
import io
import json
import logging
import os
import re
import sys
import tempfile
import threading
import urllib.parse
import urllib.request
import webbrowser
from dataclasses import dataclass
from datetime import date, datetime, timedelta, timezone
from pathlib import Path
from typing import Any

from PIL import Image, ImageDraw, ImageTk

APP_DATA_DIRECTORY = "WallpaperCurator"
DISPLAY_NAME = "Wallpaper Curator Python"
CATEGORIES = ("Eye Candy", "Space", "Featured")
MAX_IMAGE_BYTES = 50_000_000
USER_AGENT = "WallpaperCurator/1.0 (personal wallpaper app)"


def data_root() -> Path:
    local_app_data = os.environ.get("LOCALAPPDATA")
    if local_app_data:
        return Path(local_app_data) / APP_DATA_DIRECTORY
    return Path.home() / ".local" / "share" / APP_DATA_DIRECTORY


def setup_logging() -> None:
    root = data_root()
    root.mkdir(parents=True, exist_ok=True)
    logging.basicConfig(
        filename=root / "errors.log",
        level=logging.ERROR,
        format="%(asctime)s %(levelname)s %(message)s",
        encoding="utf-8",
    )


@dataclass
class Settings:
    categories: list[str]

    @classmethod
    def load(cls) -> "Settings":
        path = data_root() / "settings.json"
        try:
            raw = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}
            categories = raw.get("Categories", raw.get("categories", ["Eye Candy"]))
            if not isinstance(categories, list):
                categories = ["Eye Candy"]
        except (OSError, json.JSONDecodeError):
            categories = ["Eye Candy"]

        if len(categories) == 3 and {str(value).casefold() for value in categories} == {
            "general",
            "space",
            "featured",
        }:
            categories = ["Eye Candy"]
        normalized = []
        for value in categories:
            category = str(value)
            if category.casefold() == "general":
                category = "Eye Candy"
            else:
                category = next(
                    (known for known in CATEGORIES if known.casefold() == category.casefold()),
                    "",
                )
            if category and category not in normalized:
                normalized.append(category)
        return cls(normalized)

    def save(self) -> None:
        data_root().mkdir(parents=True, exist_ok=True)
        atomic_json(data_root() / "settings.json", {"Categories": self.categories})


@dataclass
class Candidate:
    id: str
    source: str
    title: str
    category: str
    image_url: str
    page_url: str
    width: int
    height: int
    popularity: float
    published: str | None = None
    attribution: str = ""


@dataclass
class SavedImage:
    id: str
    source: str
    title: str
    category: str
    file_path: str
    page_url: str
    saved_at: str
    attribution: str = ""

    @classmethod
    def from_json(cls, item: dict[str, Any]) -> "SavedImage":
        return cls(
            id=str(item.get("Id", item.get("id", ""))),
            source=str(item.get("Source", item.get("source", ""))),
            title=str(item.get("Title", item.get("title", ""))),
            category=str(item.get("Category", item.get("category", ""))),
            file_path=str(item.get("FilePath", item.get("file_path", ""))),
            page_url=str(item.get("PageUrl", item.get("page_url", ""))),
            saved_at=str(item.get("SavedAt", item.get("saved_at", ""))),
            attribution=str(item.get("Attribution", item.get("attribution", ""))),
        )

    def to_json(self) -> dict[str, str]:
        return {
            "Id": self.id,
            "Source": self.source,
            "Title": self.title,
            "Category": self.category,
            "FilePath": self.file_path,
            "PageUrl": self.page_url,
            "SavedAt": self.saved_at,
            "Attribution": self.attribution,
        }


def atomic_json(path: Path, payload: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary: str | None = None
    try:
        with tempfile.NamedTemporaryFile(
            "w", encoding="utf-8", dir=path.parent, delete=False
        ) as output:
            temporary = output.name
            json.dump(payload, output, ensure_ascii=False, indent=2)
            output.flush()
            os.fsync(output.fileno())
        os.replace(temporary, path)
    finally:
        if temporary and os.path.exists(temporary):
            os.unlink(temporary)


def load_history() -> list[SavedImage]:
    path = data_root() / "history.json"
    try:
        raw = json.loads(path.read_text(encoding="utf-8")) if path.exists() else []
        if not isinstance(raw, list):
            return []
        return [SavedImage.from_json(item) for item in raw if isinstance(item, dict)]
    except (OSError, json.JSONDecodeError):
        logging.exception("Could not load wallpaper history")
        return []


def save_history(history: list[SavedImage]) -> None:
    atomic_json(data_root() / "history.json", [item.to_json() for item in history])


def request_bytes(url: str, timeout: int = 45) -> bytes:
    parsed = urllib.parse.urlparse(url)
    if parsed.scheme != "https":
        raise ValueError("Only HTTPS source URLs are allowed")
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(request, timeout=timeout) as response:
        content = response.read(MAX_IMAGE_BYTES + 1)
    if len(content) > MAX_IMAGE_BYTES:
        raise ValueError("Response exceeds the 50 MB download limit")
    return content


def request_json(url: str) -> Any:
    return json.loads(request_bytes(url).decode("utf-8"))


def parse_wallhaven() -> list[Candidate]:
    url = (
        "https://wallhaven.cc/api/v1/search?sorting=toplist&topRange=1M&order=desc"
        "&categories=100&purity=100&atleast=1920x1080&ratios=landscape"
    )
    payload = request_json(url)
    output = []
    for rank, item in enumerate(payload.get("data", []), start=1):
        if item.get("purity") != "sfw":
            continue
        width, height = int(item.get("dimension_x", 0)), int(item.get("dimension_y", 0))
        if width < 1920 or height < 1080 or width < height:
            continue
        uploader = item.get("uploader") or {}
        output.append(
            Candidate(
                id=str(item.get("id", "")),
                source="Wallhaven",
                title=f"Eye Candy wallpaper {item.get('id', '')}",
                category="Eye Candy",
                image_url=str(item.get("path", "")),
                page_url=str(item.get("url", "")),
                width=width,
                height=height,
                popularity=1.0 - rank / 100.0,
                attribution=f"Uploader: {uploader['username']}" if uploader.get("username") else "",
            )
        )
    return output


def parse_nasa() -> list[Candidate]:
    end = datetime.now(timezone.utc).date()
    start = end - timedelta(days=29)
    params = urllib.parse.urlencode(
        {"date_from": start.strftime("%y%m%d"), "date_to": end.strftime("%y%m%d"), "per_page": 25}
    )
    payload = request_json(
        f"https://science.nasa.gov/wp-json/wp/v2/apod-basic?{params}"
    )
    output = []
    for item in payload if isinstance(payload, list) else []:
        if item.get("media_type") != "image":
            continue
        published = str(item.get("date", ""))
        try:
            published_date = date.fromisoformat(published)
        except ValueError:
            continue
        image_url, page_url = item.get("hdurl"), item.get("permalink")
        if not image_url or not page_url:
            continue
        output.append(
            Candidate(
                id=published,
                source="NASA APOD",
                title=str(item.get("title", "NASA APOD")),
                category="Space",
                image_url=str(image_url),
                page_url=str(page_url),
                width=1920,
                height=1080,
                popularity=0.5 + (published_date - start).days / 100,
                published=published,
                attribution=str(item.get("copyright", "")),
            )
        )
    return output


def metadata_text(info: dict[str, Any], key: str) -> str:
    raw = (info.get("extmetadata") or {}).get(key, {}).get("value", "")
    return re.sub(r"<[^>]*>", "", html.unescape(str(raw))).strip()


def parse_commons() -> list[Candidate]:
    params = {
        "action": "query",
        "generator": "categorymembers",
        "gcmtitle": "Category:Featured_pictures_on_Wikimedia_Commons",
        "gcmtype": "file",
        "gcmlimit": "50",
        "prop": "imageinfo",
        "iiprop": "url|size|extmetadata",
        "iiextmetadatafilter": "Artist|Credit|LicenseShortName",
        "format": "json",
    }
    url = "https://commons.wikimedia.org/w/api.php?" + urllib.parse.urlencode(params)
    payload = request_json(url)
    pages = (payload.get("query") or {}).get("pages") or {}
    output = []
    for page_id, item in pages.items():
        infos = item.get("imageinfo") or []
        if not infos:
            continue
        info = infos[0]
        width, height = int(info.get("width", 0)), int(info.get("height", 0))
        if width < 1920 or height < 1080 or width < height:
            continue
        title = str(item.get("title", ""))
        page_url = "https://commons.wikimedia.org/wiki/" + urllib.parse.quote(
            title.replace(" ", "_"), safe=":"
        )
        artist = metadata_text(info, "Artist")
        credit = metadata_text(info, "Credit")
        license_name = metadata_text(info, "LicenseShortName")
        attribution = " | ".join(value for value in (artist or credit, license_name) if value)
        output.append(
            Candidate(
                id=str(page_id),
                source="Wikimedia Commons",
                title=title.removeprefix("File:"),
                category="Featured",
                image_url=str(info.get("url", "")),
                page_url=page_url,
                width=width,
                height=height,
                popularity=0.5,
                attribution=attribution,
            )
        )
    return output


SOURCES = (("Wallhaven", parse_wallhaven), ("NASA APOD", parse_nasa), ("Wikimedia Commons", parse_commons))


def download_wallpaper() -> SavedImage | None:
    candidates: list[Candidate] = []
    failures: list[str] = []
    for source_name, fetch in SOURCES:
        try:
            candidates.extend(fetch())
        except Exception as error:
            logging.exception("Source %s failed", source_name)
            failures.append(f"{source_name}: {error}")

    settings = Settings.load()
    history = load_history()
    used = {(item.source, item.id) for item in history}
    available = [
        item
        for item in candidates
        if item.category in settings.categories
        and item.width >= 1920
        and item.height >= 1080
        and item.width >= item.height
        and (item.source, item.id) not in used
        and item.image_url.startswith("https://")
        and item.page_url.startswith("https://")
    ]
    if not available:
        if failures:
            raise RuntimeError(
                f"Could not retrieve wallpaper candidates ({len(failures)} source failure(s)). "
                f"See {data_root() / 'errors.log'} for details."
            )
        return None

    recent = sorted(history, key=lambda image: image.saved_at, reverse=True)
    available_categories = {item.category for item in available}
    preferred = max(
        available_categories,
        key=lambda category: next(
            (index for index, item in enumerate(recent) if item.category == category),
            len(recent) + 1,
        ),
    )
    ranks: dict[str, dict[str, int]] = {}
    for source in {item.source for item in available}:
        ordered = sorted((item for item in available if item.source == source), key=lambda item: item.popularity, reverse=True)
        ranks[source] = {item.id: index for index, item in enumerate(ordered)}

    def score(item: Candidate) -> float:
        source_ranks = ranks[item.source]
        popularity = 1.0 - source_ranks[item.id] / max(1, len(source_ranks))
        resolution = min(1.0, item.width * item.height / (3840 * 2160))
        freshness = 0.25
        if item.published:
            try:
                age = (date.today() - date.fromisoformat(item.published)).days
                freshness = max(0.0, min(1.0, 1.0 - age / 90))
            except ValueError:
                pass
        source_repeats = sum(image.source == item.source for image in recent[:7])
        return 0.55 * popularity + 0.25 * resolution + 0.20 * freshness - 0.12 * source_repeats

    available.sort(key=lambda item: (item.category == preferred, score(item)), reverse=True)
    images_dir = data_root() / "Images"
    images_dir.mkdir(parents=True, exist_ok=True)
    for item in available:
        try:
            content = request_bytes(item.image_url)
            with Image.open(io.BytesIO(content)) as image:
                image.load()
                if image.width < 1920 or image.height < 1080 or image.width < image.height:
                    continue
                image_format = image.format
                if image_format not in {"JPEG", "PNG"}:
                    continue
                width, height = image.size
            safe_title = re.sub(r"[^a-zA-Z0-9_-]+", "-", item.title).strip("-")[:65].strip("-")
            safe_title = safe_title or "wallpaper"
            safe_source = item.source.replace(" ", "-")
            extension = "jpg" if image_format == "JPEG" else "png"
            output = images_dir / (
                f"{date.today():%Y-%m-%d}_{safe_title}_{safe_source}_{item.id}.{extension}"
            )
            temporary: str | None = None
            try:
                with tempfile.NamedTemporaryFile(
                    "wb", dir=images_dir, delete=False, suffix=f".{extension}"
                ) as file:
                    temporary = file.name
                    file.write(content)
                    file.flush()
                    os.fsync(file.fileno())
                os.replace(temporary, output)
            finally:
                if temporary and os.path.exists(temporary):
                    os.unlink(temporary)
            saved = SavedImage(
                id=item.id,
                source=item.source,
                title=item.title,
                category=item.category,
                file_path=str(output),
                page_url=item.page_url,
                saved_at=datetime.now().astimezone().isoformat(),
                attribution=item.attribution,
            )
            history.append(saved)
            save_history(history)
            return saved
        except Exception as error:
            logging.exception("Candidate %s from %s failed", item.id, item.source)
            failures.append(f"{item.source} ({item.id}): {error}")

    if failures:
        raise RuntimeError(
            f"Could not download or save a wallpaper after {len(failures)} failure(s). "
            f"See {data_root() / 'errors.log'} for details."
        )
    return None


def set_wallpaper(path: str) -> bool:
    if not Path(path).is_file() or sys.platform != "win32":
        return False
    system_parameters_info = ctypes.windll.user32.SystemParametersInfoW
    system_parameters_info.argtypes = (
        ctypes.c_uint,
        ctypes.c_uint,
        ctypes.c_wchar_p,
        ctypes.c_uint,
    )
    system_parameters_info.restype = ctypes.c_bool
    return bool(system_parameters_info(20, 0, os.path.abspath(path), 3))


class TrayApplication:
    def __init__(self) -> None:
        import tkinter as tk
        from tkinter import messagebox
        import pystray

        self.tk = tk
        self.messagebox = messagebox
        self.pystray = pystray
        self.root = tk.Tk()
        self.root.withdraw()
        self.busy = False
        self.position = 0
        self.history = load_history()
        self.icon = pystray.Icon(
            DISPLAY_NAME,
            self._tray_image(),
            DISPLAY_NAME,
            pystray.Menu(
                pystray.MenuItem("Download now", self._menu_download),
                pystray.MenuItem("Set latest", self._menu_latest),
                pystray.MenuItem("Previous", self._menu_previous),
                pystray.MenuItem("Next", self._menu_next),
                pystray.MenuItem("Settings", self._menu_settings),
                pystray.MenuItem("History", self._menu_history),
                pystray.MenuItem("Open images folder", self._menu_open_folder),
                pystray.MenuItem("Exit", self._menu_exit),
            ),
        )

    @staticmethod
    def _tray_image() -> Image.Image:
        image = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
        draw = ImageDraw.Draw(image)
        draw.rounded_rectangle((2, 2, 61, 61), radius=13, fill="#31516b", outline="#d4e7ea", width=2)
        draw.rectangle((4, 4, 59, 37), fill="#477b91")
        draw.ellipse((43, 10, 54, 21), fill="#ffdb82")
        draw.polygon([(3, 44), (19, 23), (34, 43), (46, 20), (61, 45), (61, 60), (3, 60)], fill="#59a4a0")
        draw.polygon([(46, 20), (39, 30), (45, 28), (49, 32), (54, 29)], fill="#e1f2e9")
        draw.polygon([(3, 51), (19, 38), (31, 49), (45, 35), (61, 50), (61, 60), (3, 60)], fill="#1d4254")
        return image

    def run(self) -> None:
        self.icon.run_detached()
        self.root.mainloop()

    def _schedule(self, callback: Any) -> None:
        self.root.after(0, callback)

    def _menu_download(self, _icon: Any, _item: Any) -> None:
        self._schedule(self._download)

    def _menu_latest(self, _icon: Any, _item: Any) -> None:
        self._schedule(lambda: self._set_history(0))

    def _menu_previous(self, _icon: Any, _item: Any) -> None:
        self._schedule(lambda: self._set_history(self.position + 1))

    def _menu_next(self, _icon: Any, _item: Any) -> None:
        self._schedule(lambda: self._set_history(self.position - 1))

    def _menu_settings(self, _icon: Any, _item: Any) -> None:
        self._schedule(self._show_settings)

    def _menu_history(self, _icon: Any, _item: Any) -> None:
        self._schedule(self._show_history)

    def _menu_open_folder(self, _icon: Any, _item: Any) -> None:
        self._schedule(self._open_folder)

    def _menu_exit(self, _icon: Any, _item: Any) -> None:
        self._schedule(self._exit)

    def _download(self) -> None:
        if self.busy:
            return
        self.busy = True

        def worker() -> None:
            try:
                result = download_wallpaper()
                self._schedule(lambda: self._download_complete(result, None))
            except Exception as error:
                logging.exception("Tray download failed")
                self._schedule(lambda error=error: self._download_complete(None, error))

        threading.Thread(target=worker, name="WallpaperDownload", daemon=True).start()

    def _download_complete(self, saved: SavedImage | None, error: Exception | None) -> None:
        self.busy = False
        if error:
            self.messagebox.showerror(DISPLAY_NAME, str(error))
        elif saved is None:
            self.icon.notify("No eligible new wallpaper found.", DISPLAY_NAME)
        else:
            self.history = load_history()
            self.position = 0
            if self._preview(saved):
                success = set_wallpaper(saved.file_path)
                self.icon.notify(
                    f"Set {saved.title}" if success else f"Saved {saved.title}, but Windows could not set the wallpaper.",
                    DISPLAY_NAME,
                )
            else:
                self.icon.notify(f"Saved {saved.title}; not applied.", DISPLAY_NAME)

    def _preview(self, saved: SavedImage) -> bool:
        from tkinter import ttk

        window = self.tk.Toplevel(self.root)
        window.title("Wallpaper preview")
        window.geometry("900x680")
        window.minsize(640, 480)
        window.transient(self.root)
        window.grab_set()

        try:
            with Image.open(saved.file_path) as source:
                preview_image = source.copy()
                dimensions = source.size
            preview_image.thumbnail((860, 490), Image.Resampling.LANCZOS)
            photo = ImageTk.PhotoImage(preview_image)
        except Exception as error:
            window.destroy()
            self.messagebox.showerror(DISPLAY_NAME, f"Could not open preview: {error}")
            return False

        image_label = ttk.Label(window, image=photo, anchor="center")
        image_label.image = photo
        image_label.pack(fill="both", expand=True, padx=12, pady=(12, 4))
        credit = saved.attribution or "Creator credit unavailable; see the source page."
        details = ttk.Label(
            window,
            text=f"{saved.title}\n{saved.source} | {dimensions[0]} x {dimensions[1]}\nCredit: {credit}",
            justify="left",
            wraplength=850,
        )
        details.pack(fill="x", padx=16, pady=8)

        result = {"set": False}
        buttons = ttk.Frame(window)
        buttons.pack(fill="x", padx=12, pady=(0, 12))
        ttk.Button(buttons, text="Open source page", command=lambda: webbrowser.open(saved.page_url)).pack(side="left")
        ttk.Button(buttons, text="Skip", command=window.destroy).pack(side="right", padx=(8, 0))

        def apply_wallpaper() -> None:
            result["set"] = True
            window.destroy()

        ttk.Button(buttons, text="Set wallpaper", command=apply_wallpaper).pack(side="right")
        window.protocol("WM_DELETE_WINDOW", window.destroy)
        window.wait_window()
        return result["set"]

    def _set_history(self, index: int) -> None:
        self.history = sorted(load_history(), key=lambda item: item.saved_at, reverse=True)
        if not self.history:
            self.icon.notify("No downloads yet.", DISPLAY_NAME)
            return
        self.position = max(0, min(index, len(self.history) - 1))
        item = self.history[self.position]
        self.icon.notify(
            item.title if set_wallpaper(item.file_path) else "Could not set wallpaper; the image may be missing or Windows rejected it.",
            DISPLAY_NAME,
        )

    def _show_settings(self) -> None:
        from tkinter import ttk

        settings = Settings.load()
        window = self.tk.Toplevel(self.root)
        window.title("Settings")
        window.resizable(False, False)
        window.transient(self.root)
        window.grab_set()
        variables = {}
        for index, category in enumerate(CATEGORIES):
            variable = self.tk.BooleanVar(value=category in settings.categories)
            variables[category] = variable
            ttk.Checkbutton(window, text=category, variable=variable).grid(
                row=index, column=0, sticky="w", padx=16, pady=7
            )

        def save() -> None:
            Settings([category for category, variable in variables.items() if variable.get()]).save()
            window.destroy()

        ttk.Button(window, text="Save", command=save).grid(
            row=len(CATEGORIES), column=0, sticky="e", padx=16, pady=12
        )
        window.protocol("WM_DELETE_WINDOW", window.destroy)

    def _show_history(self) -> None:
        from tkinter import ttk

        self.history = sorted(load_history(), key=lambda item: item.saved_at, reverse=True)
        window = self.tk.Toplevel(self.root)
        window.title("Download history")
        window.geometry("800x440")
        listing = self.tk.Listbox(window, font=("Segoe UI", 10))
        for item in self.history[:100]:
            listing.insert("end", f"{item.saved_at[:10]} | {item.category} | {item.title} | {item.source}")
        listing.pack(fill="both", expand=True, padx=10, pady=10)
        ttk.Button(
            window,
            text="Set selected",
            command=lambda: self._set_history(listing.curselection()[0])
            if listing.curselection()
            else None,
        ).pack(anchor="e", padx=10, pady=(0, 10))

    def _open_folder(self) -> None:
        folder = data_root() / "Images"
        folder.mkdir(parents=True, exist_ok=True)
        if sys.platform == "win32":
            os.startfile(folder)  # type: ignore[attr-defined]
        else:
            webbrowser.open(folder.as_uri())

    def _exit(self) -> None:
        self.icon.stop()
        self.root.quit()
        self.root.destroy()


def main() -> int:
    parser = argparse.ArgumentParser(description="Curate and preview high-resolution wallpapers.")
    parser.add_argument("--once", action="store_true", help="Download one wallpaper without starting the tray app.")
    parser.add_argument(
        "--set-wallpaper",
        action="store_true",
        help="Apply the downloaded wallpaper in --once mode (no preview).",
    )
    args = parser.parse_args()
    setup_logging()

    if args.once:
        try:
            saved = download_wallpaper()
            if saved is None:
                return 0
            if args.set_wallpaper and not set_wallpaper(saved.file_path):
                logging.error("Saved %s but Windows could not set the wallpaper", saved.title)
                return 1
            return 0
        except Exception:
            logging.exception("One-shot operation failed")
            return 1

    if sys.platform != "win32":
        print("The tray app and wallpaper-setting feature require Windows.", file=sys.stderr)
        return 2
    try:
        TrayApplication().run()
        return 0
    except Exception:
        logging.exception("Could not start the tray application")
        print(f"Could not start the tray app. See {data_root() / 'errors.log'}.", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
