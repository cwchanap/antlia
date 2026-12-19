"""Rebuild Sha Tin and Sun Tin Wai offline with no previous bake to read."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


class ShaTinDistrictTest(unittest.TestCase):
    def test_clean_rebuild(self):
        root = Path(__file__).resolve().parents[1]
        with tempfile.TemporaryDirectory() as folder:
            project = Path(folder)
            data = project / "Data"
            data.mkdir()
            shutil.copytree(root / "Tools", project / "Tools", ignore=shutil.ignore_patterns("__pycache__"))
            for name in (
                "sha-tin-roads.json", "sha-tin-terrain.json", "sha-tin-landscape.json", "drive-directions.json",
                "sun-tin-wai-road-source.geojson", "sun-tin-wai-building-source.geojson",
                "sha-tin-district-source.json", "sha-tin-district-landscape.json",
                "sha-tin-district-building-source.json", "sha-tin-district-elevation-source.json",
            ):
                shutil.copyfile(root / "Data" / name, data / name)

            for importer in ("import_sha_tin_district.py", "import_sun_tin_wai.py"):
                subprocess.run([sys.executable, project / "Tools" / importer], cwd=project, check=True)
            for name in ("sha-tin-district.json", "sha-tin-district-scenery.json", "sun-tin-wai.json"):
                self.assertTrue((data / name).read_bytes() == (root / "Data" / name).read_bytes(), name)


if __name__ == "__main__":
    unittest.main()
