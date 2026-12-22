"""Offline access, routing and clean rebuild checks for the eastern district."""
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

import shapely as sh

import import_sha_tin_district as district
import import_tseung_kwan_o as east


class TseungKwanOTest(unittest.TestCase):
    def setUp(self):
        self.survey = east.source("source")
        self.old = east.connections()

    def validate(self):
        return district.validate_network(self.survey, self.old, east.APPROACHES)

    def test_only_surveyed_approach_leaves_sai_kung(self):
        self.assertEqual(len(self.validate()), 845)
        with self.assertRaisesRegex(ValueError, "outside the district"):
            district.validate_network(self.survey, self.old)

    def test_prohibited_turn(self):
        a, b = self.survey["drives"][0][0][:2]
        self.survey["prohibited_turns"].append([0, abs(a), abs(b)])
        with self.assertRaisesRegex(ValueError, "Invalid turn"):
            self.validate()

    def test_western_connection_needs_native_direction(self):
        self.old.reversed.remove(100166)
        with self.assertRaisesRegex(ValueError, "Invalid turn"):
            self.validate()

    def test_tighter_length_limit(self):
        row = next(r for r in self.survey["access"]["VEHICLE_RESTRICTION"] if "MAX_LENGTH" in r)
        row["MAX_LENGTH"] = "10"
        with self.assertRaisesRegex(ValueError, "Unreviewed vehicle restriction"):
            self.validate()

    def test_town_footbridges(self):
        scenery = json.loads((east.DATA / "tseung-kwan-o-scenery.json").read_bytes())
        bridges = east.source("landscape")["footbridges"]
        self.assertEqual(len({b["feature"] for b in bridges}), 9)
        buildings = sh.STRtree([sh.Polygon(b["rings"][0], b["rings"][1:])
                                for cell in scenery["cells"] for b in cell["buildings"]
                                if b["top"] - b["base"] >= 9])
        trees = sh.STRtree(sh.points(scenery["trees"]))
        for bridge in bridges:
            axis = sh.LineString([bridge["start"], bridge["end"]])
            # Each end extends two metres into a podium after footprint trimming.
            for end in axis.boundary.geoms:
                self.assertLess(end.distance(buildings.geometries[buildings.nearest(end)]), 2, bridge["id"])
            self.assertGreaterEqual(axis.distance(trees.geometries[trees.nearest(axis)]),
                                    bridge["width"]/2 + 3, bridge["id"])

    def test_shoreline_and_planting(self):
        water = sh.union_all([sh.Polygon(ring) for ring in east.source("landscape")["water"]])
        network = json.loads((east.DATA / "tseung-kwan-o.json").read_bytes())
        # Only the two Cross Bay Link carriageways should leave dry land.
        crossings = set()
        for road in network["roads"]:
            line = sh.LineString([(x, z) for x, _, z in road["points"]])
            if line.intersects(water):
                self.assertTrue(road["deck"], road["id"])
                crossings.add(road["id"])
        self.assertEqual(crossings, {278088, 278103, 278114, 278115, 278128})
        scenery = json.loads((east.DATA / "tseung-kwan-o-scenery.json").read_bytes())
        trees = sh.points(scenery["trees"])
        self.assertFalse(sh.intersects(water, trees).any())
        buildings = sh.STRtree([sh.Polygon(b["rings"][0], b["rings"][1:])
                                for cell in scenery["cells"] for b in cell["buildings"]])
        self.assertFalse(buildings.query(trees, predicate="intersects").size)
        self.assertFalse(any(9210 < x < 9420 and z > 0 for x, _, z in scenery["piers"]))

    def test_clean_rebuild(self):
        root = Path(__file__).resolve().parents[1]
        with tempfile.TemporaryDirectory() as folder:
            project = Path(folder)
            data = project / "Data"
            data.mkdir()
            shutil.copytree(root / "Tools", project / "Tools", ignore=shutil.ignore_patterns("__pycache__"))
            for name in ["drive-directions", "kowloon-area-roads", *(f"{east.PREFIX}-{s}" for s in east.SOURCES)]:
                shutil.copyfile(root / "Data" / (name+".json"), data / (name+".json"))
            subprocess.run([sys.executable, project / "Tools/import_tseung_kwan_o.py"], cwd=project, check=True)
            for name in ("tseung-kwan-o.json", "tseung-kwan-o-scenery.json"):
                self.assertTrue((data / name).read_bytes() == (root / "Data" / name).read_bytes(), name)


if __name__ == "__main__":
    unittest.main()
