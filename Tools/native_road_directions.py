"""Match KMZ paths to Transport Department native digitization for signed road validation."""
import json

from pyproj import Transformer
from shapely.geometry import LineString


def reversed_digitization(data, features, survey_name, required_ids, *, tolerances=None):
    """Match the official native vertex order, including closed roads."""
    response = json.loads((data / survey_name).read_bytes())['response']
    required = set(required_ids)
    records = {'TD_' + str(row['attributes']['ROUTE_ID']): row for row in response['features']}
    if (response['spatialReference']['latestWkid'] != 2326 or records.keys() != required
            or len(records) != len(response['features'])):
        raise ValueError(f'{survey_name} needs a native HK1980 direction record for each itinerary section')

    to_grid = Transformer.from_crs(4326, 2326, always_xy=True)
    reversed_ids = set()
    stations = [i / 100 for i in range(101)]
    for feature in features:
        properties = feature['properties']
        ident = properties['source_id']
        if ident not in required:
            continue
        record = records.pop(ident)
        paths = record['geometry']['paths']
        if len(paths) != 1 or str(record['attributes']['TRAVEL_DIRECTION']) != properties['TRAVEL_DIRECTION']:
            raise ValueError(f'{ident} direction code or path count differs between the native and KMZ records')
        native = LineString(paths[0])
        kmz = LineString([to_grid.transform(*point[:2]) for point in feature['geometry']['coordinates']])
        # Endpoints alone cannot distinguish the two directions around the lookout loop.
        tolerance = (tolerances or {}).get(ident, .05)
        def matches(reverse):
            return all(native.interpolate(t, normalized=True).distance(
                kmz.interpolate(1 - t if reverse else t, normalized=True)) < tolerance for t in stations)

        forward, backward = matches(False), matches(True)
        if forward == backward:
            raise ValueError(f'{ident} has no unique surveyed digitization direction')
        if backward:
            reversed_ids.add(ident)
    if records:
        raise ValueError(f'Missing KMZ roads for {survey_name}: {sorted(records)}')
    return reversed_ids
