"""Rebuild Sha Tin and Sun Tin Wai offline with no previous bake to read."""
from pathlib import Path
import hashlib
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import numpy as np
from shapely.geometry import LineString

import import_sha_tin_district as district


class ShaTinDistrictTest(unittest.TestCase):
    def test_speed_values(self):
        props = dict(SPEED_LIMIT_ID="149302", ROAD_ROUTE_ID="57218", BOUND="0", SPEED_LIMIT="30 km/h")
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "SPEED_LIMIT.kmz"
            with zipfile.ZipFile(path, "w") as kmz:
                kmz.writestr("doc.kml", "<Placemark >" + "".join(f"<td>{k}</td><td>{v}</td>" for k, v in props.items()))
            receipt = dict(sha256=hashlib.sha256(path.read_bytes()).hexdigest())
            survey = dict(metadata=dict(archive=dict(SPEED_LIMIT=receipt)), roads=[[57218]],
                          postings={"57218": [dict(properties=props)]})
            district.verify_td(path.parent, survey)
            for key, value in (("SPEED_LIMIT", "50 km/h"), ("BOUND", "1"), ("ROAD_ROUTE_ID", "57219")):
                with self.subTest(key=key), patch.dict(props, {key: value}), self.assertRaisesRegex(ValueError, "speed|Speed"):
                    district.verify_td(path.parent, survey)

    def test_access_limits(self):
        selected = dict(ROAD_ROUTE_ID="149034", VR_ID="140093", MAX_HEIGHT="4.6", BOUND="0")
        row = dict(selected, MAX_WEIGHT="&lt;Null&gt;", MAX_WIDTH="&lt;Null&gt;")
        self.assertEqual(district.access_record(row), selected)
        for key in ("MAX_WEIGHT", "MAX_WIDTH", "MAX_LENGTH", "MAX_AXLE_WEIGHT"):
            self.assertNotEqual(district.access_record(dict(row, **{key: "2"})), selected)

    def test_retained_road_under_deck(self):
        old = {1: LineString([(5, 0), (5, 20)])}
        with patch.object(district, "existing_roads", return_value=old):
            for height, deck, expected in ((7, True, [3]), (0, True, [0]), (7, False, [0])):
                road = dict(points=[[0, height, 10], [10, height, 10]], width=7, deck=deck, tunnel=False)
                district.verge_masks([road], np.zeros((2, 2)), [0, 0])
                self.assertEqual(road["verges"], expected)

    def test_endpoint_bridge(self):
        labels = district.endpoint_labels("abcd", [(0, 0), (.03, 0), (.015, 0), (.06, 0)])
        self.assertEqual(labels["a"], labels["b"])
        self.assertEqual(labels["b"], labels["c"])
        self.assertNotEqual(labels["c"], labels["d"])

    def test_failed_scenery_publish(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(district, "DATA", Path(folder)):
            roads, scene = Path(folder) / "roads", Path(folder) / "scene"
            roads.write_bytes(b"old")
            scene.mkdir()  # A directory cannot be replaced by the staged file.
            with self.assertRaises(OSError):
                district.publish((roads, b"new"), (scene, b"new"))
            self.assertEqual(roads.read_bytes(), b"old")
            self.assertTrue(scene.is_dir())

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
