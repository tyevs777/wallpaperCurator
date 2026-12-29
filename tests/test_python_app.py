import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from python_app import wallpaper_curator as app


class SettingsTests(unittest.TestCase):
    def test_legacy_defaults_migrate_to_eye_candy_only(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "settings.json"
            path.write_text(
                json.dumps({"Categories": ["General", "Space", "Featured"]}),
                encoding="utf-8",
            )
            with patch.object(app, "data_root", return_value=Path(directory)):
                self.assertEqual(app.Settings.load().categories, ["Eye Candy"])

    def test_custom_categories_are_normalized_and_deduplicated(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "settings.json"
            path.write_text(
                json.dumps({"Categories": ["General", "Eye Candy", "Space", "unknown"]}),
                encoding="utf-8",
            )
            with patch.object(app, "data_root", return_value=Path(directory)):
                self.assertEqual(app.Settings.load().categories, ["Eye Candy", "Space"])

    def test_category_matching_is_case_insensitive(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "settings.json"
            path.write_text(json.dumps({"Categories": ["space", "featured"]}), encoding="utf-8")
            with patch.object(app, "data_root", return_value=Path(directory)):
                self.assertEqual(app.Settings.load().categories, ["Space", "Featured"])


class HistoryTests(unittest.TestCase):
    def test_history_uses_csharp_property_names_and_reads_old_entries(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            item = app.SavedImage(
                id="abc",
                source="Wallhaven",
                title="Test",
                category="Eye Candy",
                file_path=str(root / "image.jpg"),
                page_url="https://wallhaven.cc/w/abc",
                saved_at="2026-01-01T00:00:00+00:00",
                attribution="Uploader: artist",
            )
            with patch.object(app, "data_root", return_value=root):
                app.save_history([item])
                payload = json.loads((root / "history.json").read_text(encoding="utf-8"))
                self.assertEqual(payload[0]["Attribution"], "Uploader: artist")
                (root / "history.json").write_text(
                    json.dumps([{key: value for key, value in payload[0].items() if key != "Attribution"}]),
                    encoding="utf-8",
                )
                self.assertEqual(app.load_history()[0].attribution, "")


class SafetyTests(unittest.TestCase):
    def test_request_rejects_non_https_before_network_access(self):
        with self.assertRaisesRegex(ValueError, "Only HTTPS"):
            app.request_bytes("http://example.invalid/image.jpg")

    def test_wallpaper_setting_is_false_off_windows(self):
        with patch.object(app.sys, "platform", "linux"):
            self.assertFalse(app.set_wallpaper("missing.jpg"))

    def test_commons_metadata_decodes_and_strips_markup(self):
        info = {
            "extmetadata": {
                "Artist": {"value": "<a href='https://example.org'>Artist &amp; Co.</a>"}
            }
        }
        self.assertEqual(app.metadata_text(info, "Artist"), "Artist & Co.")


if __name__ == "__main__":
    unittest.main()
