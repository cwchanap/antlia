"""Refresh the reviewed Kowloon, Wong Tai Sin and western New Territories sites from iB1000 sheets.

Offline rebuild: .venv-geodata/bin/python Tools/import_east_open_spaces.py
Verified source refresh: --extract CACHE_DIR TILE_MANIFEST_JSON. Downloads are staged separately.
"""
import hashlib
import json
import math
import random
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile
from collections import Counter, defaultdict
from pathlib import Path

from pyproj import Transformer
from shapely import STRtree, constrained_delaunay_triangles, make_valid, union_all
from shapely.geometry import LineString, Point, Polygon, box, shape
from shapely.ops import nearest_points, polylabel

from import_buildings import LANDMARK_LAYOUT_IDS, WIDE
from import_map import ORIGIN, ROOT, local
from import_open_spaces import encoded, replace_outputs

SOURCE = ROOT / 'Data/east-kowloon-open-spaces-source.geojson'
KOWLOON_CITY_SOURCE = ROOT / 'Data/kowloon-city-open-spaces-source.geojson'
WONG_TAI_SIN_SOURCE = ROOT / 'Data/wong-tai-sin-open-spaces-source.geojson'
WONG_TAI_SIN_DISTRICT_SOURCE = ROOT / 'Data/wong-tai-sin-district-open-spaces-source.geojson'
WONG_TAI_SIN_DISTRICT_BOUNDARY = ROOT / 'Data/wong-tai-sin-district-boundary.geojson'
WONG_TAI_SIN_FOLLOWUP_SOURCE = ROOT / 'Data/wong-tai-sin-follow-up-open-spaces-source.geojson'
KWUN_TONG_SOURCE = ROOT / 'Data/kwun-tong-open-spaces-source.geojson'
KWUN_TONG_BOUNDARY = ROOT / 'Data/kwun-tong-district-boundary.geojson'
SHAM_SHUI_PO_SOURCE = ROOT / 'Data/sham-shui-po-open-spaces-source.geojson'
SHAM_SHUI_PO_DISTRICT_BOUNDARY = ROOT / 'Data/sham-shui-po-district-boundary.geojson'
TARGET = ROOT / 'Data/east-kowloon-open-spaces.json'
KOWLOON_INFILL_BUILDING_INPUT = 'Data/kowloon-infill-layout.json'
# Nonmetadata content of the reviewed 88-site release before the waterfront append.
STONECUTTERS_RECREATION_BODY_SHA256 = '9ef16905b8d1a54d10ab32e697b5d418f03796f13542ca8ecc01c52f65a579a0'
# The approved waterfront release uses this survey content and clearance geometry.
STONECUTTERS_RECREATION_SURVEY_SHA256 = '0056a170dc814006c25a7aa8ec051dc795cbd4ebb8ce93ba9f59cf8d29658644'
STONECUTTERS_RECREATION_CLEARANCE_SHA256 = '2ec5830fe11f36ca4517e8f6d13bedfb0bee27bd77a4073d078863beab635171'
WONG_TAI_SIN_FOLLOWUP_CLEARANCE_SHA256 = '1adfda54d28cc72f6f5bbce45ebf60c26a79d8d74d9b2ec99f3e0c3a2f799cef'
TAI_HOM_RECREATION_CLEARANCE_SHA256 = 'afb7dda2ec785b27033aa731d84f23ddc99b5e80cf83e609259eee78f644bbdc'
TAI_HOM_RECREATION_BODY_SHA256 = 'c1803ae60f54cd439c5c5c8a5ea35aa8675fb2369631dec7a9c5ec9521aeda4a'
KWUN_TONG_RECREATION_CLEARANCE_SHA256 = '6bdaf5c1985b17a388c032b9f691884041283a62217dc5f5fb822eeb5dd22ec2'
KWUN_TONG_ROAD_CLEARANCE_SHA256 = '245cbe35c328e748f874a7929ac66f6f535675bc8311c02aa0849acec166d800'
KWUN_TONG_TOWN_ROAD_CLEARANCE_SHA256 = '50c6b2b01b902d0e4b3356f45553bdb7d718758dd028798c672ba876797ac9ae'
KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256 = 'd22c18855e9a63054cb5d77f63d10d1d300958bc81954a51aaf63f6a018ab844'
KWUN_TONG_TOWN_RECREATION_BODY_SHA256 = '72fc424aa92634a0a1c46f88abd84af84621018ee13a4712eb495afa401f93c8'
KWUN_TONG_SITE_GEOMETRY_SHA256 = 'acfc2bef9e30265903ad6fa847815b5539d3f405208d98c185a221016f0b8f97'
WONG_TAI_SIN_FOLLOWUP_SITE_GEOMETRY_SHA256 = 'dded5fc07b3de39542555afbe35a91c50554229287c1a7d0fbe76821b28d7022'
BEFORE_KWUN_TONG_RECREATION_BODY_SHA256 = 'b016c540682ff4f7ecadaf89c82914012737e9c5c277d5eb270362ddab89ecde'
BEFORE_KWUN_TONG_LAYOUT_COUNTS = {'sites': 91, 'gardens': 91, 'fixtures': 4762, 'paving': 151669}
STONECUTTERS_LAYOUT_COUNTS = {'sites': 88, 'gardens': 88, 'fixtures': 4752, 'paving': 151011}
STONECUTTERS_BASELINE_CLEARANCE_SHA256 = 'c8efdfdc7c69c5f3494f0584b305ec54e5d819bb29ae051fdd91206018915fdc'
STONECUTTERS_BASELINE_CLEARANCE_KEY = 'stonecutters_baseline_clearance_sha256'
RECREATION_ROAD_ANCHOR_SHA256 = {
    'TD_103841': 'eab0a1f2d12f87a0443a3778cad508529b68a6da497670d24ab34e5e7664c094',
    'TD_103842': 'a53bb52dfd6432123ca9559dd5c436219446bffab2fa0790f13e253f9267700a',
    'TD_103923': 'f9a90ab9d54ad45098f00ffee561fc87c4d2e84d8bac0fcbdc34aac1e0de5825',
}
REVIEWED_RECREATION_ROAD_ANCHORS = {
    'ab2d0bc3b87a985465502e08a12f7f68b0b4db6200cdfc352930239518513df2': ('TD_103841',),
    '0f8c6a55dbf1000bb6fcfd20590d62ddf404f58c48e75c7f411326925c86d10d': ('TD_103841',),
    '38223862062aee407efc6f59b0948433c89e9fd92200f1d50b3e62bf5234dc09': ('TD_103841', 'TD_103842'),
    KWUN_TONG_ROAD_CLEARANCE_SHA256: ('TD_103841', 'TD_103842', 'TD_103923'),
    KWUN_TONG_TOWN_ROAD_CLEARANCE_SHA256: ('TD_103841', 'TD_103842', 'TD_103923'),
}
NAN_LIAN_SITE_ID = '1503005988'
NGAU_CHI_WAN_SITE_ID = '1503006061'
WONG_TAI_SIN_SQUARE_ID = '1810008693'
SHUNG_LING_SITE_ID = '1503005949'
FIXTURE_FREE_SITES = frozenset({NAN_LIAN_SITE_ID, WONG_TAI_SIN_SQUARE_ID, SHUNG_LING_SITE_ID})
KWUN_TONG_SITTING_OUT_AREA = '1503006072'
SITES = {
    '1503005871': 'Hutchison Park', '1503005901': 'Tai Wan Shan Park',
    '1503005881': 'Hoi Sham Park', '1503005751': 'Ko Shan Road Park',
    '1503005870': 'To Kwa Wan Recreation Ground', '1503005863': 'Kowloon Walled City Park',
    '1503005866': 'Carpenter Road Park', '1503005714': 'Kowloon Tsai Park',
    '1910071209': 'Hung Hom Harbourfront', '1503005853': 'Morse Park',
    '1503005716': 'Junction Road Park', '1503005939': 'Choi Hung Road Playground',
    '1503005718': 'Lion Rock Park', '1910059822': 'Diamond Hill Water Feature Park',
    '1503005810': 'Ma Chai Hang Recreation Ground', '1503005961': 'Fung Tak Park',
    '1910064509': 'Hoi Fan Road Park', '1503000381': 'Central Kwai Chung Park',
    '1503005413': 'Shek Kip Mei Park', '1503000390': 'Lai Chi Kok Park',
    '1503005076': 'Nam Cheong Park', '1503000414': 'Shing Mun Valley Park',
    '1910069198': 'Kwai Chung Park', '1503000199': 'Tsuen Wan Park',
    '1810011761': 'Tsuen Wan Riviera Park',
    '1910053970': 'West Kowloon Art Park', '1910053968': 'West Kowloon Waterfront Promenade',
    '1503005535': 'Signal Hill Garden', '1503005281': 'King George V Memorial Park',
    '1810014504': "King's Park Rest Garden", '1810044652': 'Man Cheong Street Park',
    '1503005514': "King's Park Recreation Ground", '1910056230': 'Hoi Fai Road Park',
    '1810032161': 'Hoi Fai Road Promenade', '1910062401': 'Hoi Fai Road Playable Space',
    '1503005115': 'Lok Kwan Street Park', '1503005152': 'Sycamore Playground',
    '1503005112': 'Tung Chau Street Park', '1503005184': 'Maple Street Playground',
    '1503005071': 'Sham Shui Po Park', '1503005077': 'Sham Shui Po Park Stage 2',
    '1503005508': 'Cornwall Street Park',
    '1503005450': 'Tai Hang Tung Recreation Ground',
    '1503005180': 'Nam Cheong Street Sitting-out Area No. 1',
    '1503005170': 'Nam Cheong Street Sitting-out Area No. 2',
    '1503005157': 'Nam Cheong Street Sitting-out Area No. 3',
    '1503005144': 'Nam Cheong Street Sitting-out Area No. 4',
    '1503005135': 'Nam Cheong Street Sitting-out Area No. 5',
    '1503005123': 'Nam Cheong Street Sitting-out Area No. 6',
    '1810015202': 'Salisbury Garden', '1503005628': 'Tsim Sha Tsui Promenade',
    '1503005539': 'To Yuen Street Playground',
    '1503005553': 'Kent Road Garden',
    '1503005688': 'Kam Shing Road Recreation Ground',
    '1503005627': "Cornwall Street Children's Playground",
    '1503005605': 'Cornwall Street/Ede Road Garden',
    '1502005648': 'Dorset Crescent Rest Garden'
}
SITE_BOUNDS = {
    '1503005871': [1826.7959910512027, -1521.0092856069375, 1997.8916879763524, -1306.9636430950327],
    '1503005901': [2037.6486812819355, -1278.063228570602, 2173.1167578527516, -1175.2341889791328],
    '1503005881': [1871.9432176891537, -2313.0317466918095, 2098.9824712245095, -1907.50746359212],
    '1503005751': [1150.5355297886654, -2311.348484227767, 1488.8607329272077, -1980.592032698378],
    '1503005870': [1776.6033510928078, -2791.75414020496, 1989.0173508778378, -2584.594445656426],
    '1503005863': [1713.639059908951, -4257.891011711707, 1980.2293124785942, -4037.4259302626224],
    '1503005866': [1532.3517004685953, -4161.18955329226, 2063.6765085864463, -3965.8787816273525],
    '1503005714': [1017.1909054534431, -4443.349740243774, 1358.1608900809742, -3849.1581288892426],
    '1910071209': [996.1195523483505, -509.6529589592727, 1104.5937895171367, -250.0385285930514],
    '1503005853': [1760.3173751329005, -5119.457393558613, 2288.845400516954, -4427.280784936417],
    '1503005716': [1111.5256304827312, -4950.948383086019, 1362.970881793604, -4737.835897821695],
    '1503005939': [2383.6107490413233, -4923.582929906242, 2702.2700728422237, -4616.948406871777],
    '1503005718': [970.8043299925458, -5773.7397669791135, 1328.0121736031258, -5398.5069190814365],
    '1910059822': [2677.233575864375, -5076.5110562881055, 3118.7957031399997, -4844.495887636024],
    '1503005810': [1596.190587643832, -5569.804171876455, 1779.3897064693133, -5405.642652004627],
    '1503005961': [2579.047443432498, -5372.188813796862, 2689.693166883958, -5229.831197913318],
    '1910064509': [-1732.3521805766952, -3082.8655755309037, -1595.4998534662866, -2860.294866206161],
    '1503000381': [-4224.798083177408, -7272.529653382138, -3844.879898541535, -6308.095521732379],
    '1503005413': [-377.5248763264252, -4941.30469055476, -58.370218496456424, -4328.298200843563],
    '1503000390': [-3848.078468328502, -5148.89470854557, -3078.5897515369866, -4167.693809688551],
    '1503005076': [-1734.542226475257, -3399.3829735405134, -1385.123684107868, -3024.9134984630628],
    '1503000414': [-4962.622008269732, -9275.338028197904, -4251.971198185875, -8693.337462672245],
    '1910069198': [-5738.491640333387, -6589.061843381081, -5436.021150340948, -6399.916456318958],
    '1503000199': [-6528.625296719309, -8184.949144270538, -5964.900747322041, -7708.218422287199],
    '1810011761': [-6275.605829581109, -7799.665424696743, -6056.081895757306, -7284.462980134114],
    '1910053970': [-1831.0353809512374, -709.5238493750487, -1309.2104412691604, -418.2179236684354],
    '1910053968': [-1844.9970041881563, -779.2609975340628, -1385.0293145235157, -412.86686047887343],
    '1503005535': [145.52016642531788, -177.0681259898693, 298.7952849282159, -76.28345295586243],
    '1503005281': [-522.6205778570213, -1192.990912212117, -332.0936352142512, -979.7224756516015],
    '1810014504': [-113.5994242313828, -2093.2157491966536, 262.1135745788614, -1697.527859509935],
    '1810044652': [-714.2778014037433, -1545.1126765177023, -493.3505960595956, -1467.5739388310212],
    '1503005514': [51.23933942903191, -1823.6672282809404, 230.3236804541109, -1655.4714192484646],
    '1910056230': [-1789.642927451708, -2504.886635238703, -1580.0835295479185, -2431.2678908980406],
    '1810032161': [-1554.1739178593814, -2456.1283240504367, -1306.6522404973896, -2379.672410957372],
    '1910062401': [-1363.0572002526908, -2451.042414745998, -1288.7521186363074, -2382.426637521099],
    '1503005115': [-1274.1720652979172, -3237.2806001490662, -1172.5071260522582, -3139.8277085772716],
    '1503005152': [-1017.8655269765485, -3340.365202545591, -894.8959111937979, -3239.243753954827],
    '1810015202': [-16.222274335771317, 46.34833773822592, 107.6766580037026, 187.49272546624837],
    '1503005628': [47.097204680243934, -563.1437743563861, 1497.657196720194, 234.52322778670478],
    '1503005112': [-1588.0, -3665.0, -1155.0, -3307.0],
    '1503005184': [-755.5, -3707.5, -666.5, -3576.5],
    '1503005071': [-1767.5, -4082.0, -1493.5, -3822.0],
    '1503005077': [-1574.0, -4229.5, -1444.5, -4104.5],
    '1503005508': [-34.684, -5001.113, 291.41, -4727.462],
    '1503005450': [-229.0, -3824.0, -33.0, -3535.0],
    '1503005180': [-800.5, -4006.0, -765.5, -3967.0],
    '1503005170': [-882.0, -3960.0, -803.5, -3867.5],
    '1503005157': [-964.5, -3849.0, -895.5, -3769.5],
    '1503005144': [-1022.0, -3755.5, -972.5, -3700.0],
    '1503005135': [-1074.5, -3672.0, -1042.0, -3635.5],
    '1503005123': [-1164.5, -3565.0, -1131.0, -3527.5],
    '1503005539': [123.13099230492396, -4507.785661290719, 311.5588637507497, -4372.92891861463],
    '1503005553': [274.28299674953536, -4976.053088604485, 356.76591380939664, -4842.823513774506],
    '1503005688': [888.7075355264844, -4971.8356200062335, 957.0683793298907, -4923.595133201732],
    '1503005627': [565.2197060929971, -4999.5485865793025, 647.1870113841206, -4912.513075648936],
    '1503005605': [521.3739568407511, -5084.048885132747, 562.6412497623163, -5042.671667403392],
    '1502005648': [531.8485767517519, -4901.547815149071, 572.3166904735032, -4864.117693043855]
}
SITE_AREAS = {
    '1503005870': 24129.94, '1503005866': 57783.76, '1503005714': 151727.3,
    '1503005863': 30698.27, '1503005901': 9752.8, '1503005871': 24977.52,
    '1910071209': 13430.51, '1503005751': 51213.79, '1503005881': 32665.73,
    '1503005853': 138311.6389966884, '1503005716': 34258.67063764957,
    '1503005939': 40047.64332197038, '1503005718': 63997.520086180004,
    '1910059822': 28530.14636659569, '1503005810': 20193.488710215668,
    '1503005961': 10929.43612446799,
    '1910064509': 16418.810903934194, '1503000381': 105755.54982705388,
    '1503005413': 79801.42638753576, '1503000390': 221549.941513457,
    '1503005076': 47091.25146438434, '1503000414': 150237.2351947325,
    '1910069198': 15853.528033861303, '1503000199': 69395.69676229537,
    '1810011761': 43016.26394057317,
    '1910053970': 99677.2820046619,
    '1910053968': 6432.290492387278,
    '1503005535': 11547.961327522948, '1503005281': 13586.283568312276,
    '1810014504': 36266.53750994386, '1810044652': 10427.386024104726,
    '1503005514': 18393.355258367916, '1910056230': 9224.006733543949,
    '1810032161': 4319.435964020405, '1910062401': 1277.1171287110856,
    '1503005115': 9353.440140114008, '1503005152': 6204.625105055409,
    '1810015202': 11576.070459787783, '1503005628': 22131.935354565583,
    '1503005112': 44882.37, '1503005184': 7404.41,
    '1503005071': 29806.73, '1503005077': 8728.01,
    '1503005508': 23984.65,
    '1503005450': 46914.57, '1503005180': 464.88,
    '1503005170': 1301.54, '1503005157': 1093.88,
    '1503005144': 723.40, '1503005135': 356.09,
    '1503005123': 377.91,
    '1503005539': 6059.90, '1503005553': 4838.52,
    '1503005688': 1694.16, '1503005627': 5343.39,
    '1503005605': 404.36, '1502005648': 594.10
}
GROUND_SCOPE_SITE_IDS = frozenset({'1810015202', '1503005628', '1503005508'})
SIDE_ROAD_SITE_IDS = frozenset({
    '1503005535', '1503005281', '1810015202', '1503005628'
})
SIT_OUT_SITE_IDS = frozenset({
    '1503005180', '1503005170', '1503005157', '1503005144', '1503005135', '1503005123'
})
COMPACT_PLAZA_SITE_IDS = frozenset({'1503005605', '1502005648', KWUN_TONG_SITTING_OUT_AREA})
SIT_OUT_BENCH_POSITIONS = {
    '1503005180': ((-771.5, -4000.5), 1),
    '1503005170': ((-856.25, -3897), 1),
    '1503005157': ((-958.25, -3775.25), 1),
    '1503005144': ((-979, -3750), 1),
    '1503005135': ((-1062.6, -3649.3), .9),
    '1503005123': ((-1159.5, -3532.2), .8),
}
REVIEWED_ACCESS_ROUTES = {
    '1503005077': ((-1501, -4110), (-1556, -4043)),
    '1503005553': ((280, -4960), (211.171, -5015.263)),
    '1503005605': ((559, -5048), (581, -5042)),
    '1810047476': ((2525.147141376393, -6148.702068838683), (2531.770507462765, -6123.314576090888)),
}
SHAM_SHUI_PO_PLANTERS = {
    '1503005114': ((-1264.9268962306705, -4621.293219551484), 3.5),
    '1503005034': ((-2139.5916974264896, -5039.4281513154565), 2.5),
}
SITE_WITHOUT_FIXTURE_REQUIREMENT = frozenset({
    '1910062401', '1503005184', '1503005077', '1503005688', '1502005648'
}) | SIT_OUT_SITE_IDS
SHORELINE = json.loads((ROOT / 'Data/east-kowloon-shoreline.geojson').read_text())['metadata']
INDEX_URL = SHORELINE['source']
# The official iB1000 query extends north beyond the current terrain coast bounds.
BBOX = (114.1, 22.295, 114.204, 22.38)
CACHE = Path('/tmp/antila-west-kowloon-2026-11-17/tiles')
INDEX_RESPONSE = ROOT / 'Data/kowloon-open-spaces-index.json'
INDEX_SHA256 = 'de172d2216a2c0d9a7d67979a03e133019348096b3c8b159a0f13f55e4332667'
COAST_FILES = (
    ROOT / 'Data/east-kowloon-coast.json', ROOT / 'Data/west-kowloon-coast.json',
    ROOT / 'Data/lai-chi-kok-coast.json', ROOT / 'Data/kwai-chung-coast.json',
    ROOT / 'Data/tsuen-wan-coast.json'
)
NS = {'g': 'http://www.opengis.net/gml', 'f': 'http://www.safe.com/gml/fme'}
LAYERS = ('Site', 'BuiltStructurePolygon')
KINDS = {'FOF': 'field', 'BAC': 'court', 'TEC': 'court', 'RAT': 'track'}
EXPECTED_SPORT_FRAGMENTS = {
    '1500001706': ('11-NE-21A', '11-NE-21C'),
    '1500004972': ('11-NE-21C',), '1500004971': ('11-NE-21C',),
    '1910087164': ('11-NE-16C',), '1910087165': ('11-NE-16C',),
    '1910087166': ('11-NE-16C',), '1910087167': ('11-NE-16C',),
    '1500001704': ('11-NE-16C',), '1500001702': ('11-NE-16C',),
    '1500001703': ('11-NE-16C',), '1500002363': ('11-NW-20D',),
    '1500001700': ('11-NE-16A',), '1500001701': ('11-NE-16A',),
    '1500001698': ('11-NE-16A',), '1500001699': ('11-NE-16A',),
    '1500001652': ('11-NE-11A',), '1500001648': ('11-NE-11A',),
    '1500001649': ('11-NE-11A',), '1500001650': ('11-NE-11A',),
    '1500001651': ('11-NE-11A',), '1810060612': ('11-NW-15B',),
    '1500001950': ('11-NW-10D', '11-NW-15B'),
    '1500001887': ('11-NW-15B',),
    '1500001948': ('11-NW-10D', '11-NW-15B'),
    '1500001949': ('11-NW-10D', '11-NW-15B'),
    '1500001881': ('11-NW-15B',), '1500001883': ('11-NW-15B',),
    '1500001874': ('11-NW-15B',),
    '1500001891': ('11-NW-10D',), '1500001892': ('11-NW-10D',),
    '1500001893': ('11-NW-10D',), '1500001894': ('11-NW-10D',),
    '1500001896': ('11-NW-10D',), '1500001897': ('11-NW-10D',),
    '1500001898': ('11-NW-10D',), '1500001899': ('11-NW-10D',),
    '1500001900': ('11-NW-10D',), '1500001901': ('11-NW-10D',),
    '1910085624': ('11-NE-1C', '11-NE-6A', '11-NW-10B', '11-NW-5D'),
    '1810000218': ('11-NE-6A', '11-NE-6C'),
    '1500001593': ('11-NE-6A',), '1500001585': ('11-NE-6A',),
    '1500001584': ('11-NE-6A',), '1500001583': ('11-NE-6A',),
    '1910084728': ('11-NE-6C',), '1810000220': ('11-NE-6C',),
    '1810000219': ('11-NE-6C',), '1810000217': ('11-NE-6C',),
    '1810000193': ('11-NE-6C',), '1500001608': ('11-NE-6C',),
    '1500001607': ('11-NE-6C',), '1500001606': ('11-NE-6C',),
    '1500001605': ('11-NE-6C',), '1500001604': ('11-NE-6C',),
    '1500001603': ('11-NE-6C',),
    '1500001622': ('11-NE-6B', '11-NE-6D'),
    '1500001621': ('11-NE-6B', '11-NE-6D'),
    '1500004960': ('11-NE-6D',), '1500004959': ('11-NE-6D',),
    '1500001618': ('11-NE-6D',), '1500001617': ('11-NE-6D',),
    '1500001616': ('11-NE-6D',),
    '1500002747': ('11-NW-10D',), '1500001940': ('11-NW-10D',),
    '1500001939': ('11-NW-10D',), '1500001938': ('11-NW-10D',),
    '1500001937': ('11-NW-10D',), '1500001936': ('11-NW-10D',),
    '1500001935': ('11-NW-10D',), '1500001934': ('11-NW-10D',),
    '1500001932': ('11-NW-10D',),
    '1500000750': ('6-SE-20D',), '1500000753': ('6-SE-20D',),
    '1500000756': ('6-SE-25B',), '1500000757': ('6-SE-25B',),
    '1500000760': ('6-SE-25B',), '1500001283': ('7-SW-16B',),
    '1500001285': ('7-SW-16B',), '1500001287': ('7-SW-11D',),
    '1500001289': ('7-SW-11D',), '1500001358': ('7-SW-22C',),
    '1500001359': ('7-SW-22C',), '1500001360': ('7-SW-22C',),
    '1500001361': ('7-SW-22C',), '1500001811': ('11-NW-7C',),
    '1500001812': ('11-NW-7C',), '1500001813': ('11-NW-7C',),
    '1500001817': ('11-NW-7C',), '1500001822': ('11-NW-7C',),
    '1500001823': ('11-NW-7A',), '1500001906': ('11-NW-9D',),
    '1500001913': ('11-NW-9D',), '1500001923': ('11-NW-9D',),
    '1500001924': ('11-NW-9D',), '1500001925': ('11-NW-9D',),
    '1500001926': ('11-NW-9D',), '1500001927': ('11-NW-9D',),
    '1500001928': ('11-NW-9D',), '1500001929': ('11-NW-9D',),
    '1500001930': ('11-NW-9D',), '1500004915': ('6-SE-20D',),
    '1500004916': ('6-SE-20D',), '1500004917': ('6-SE-25B',),
    '1500004918': ('6-SE-25B',), '1500004927': ('7-SW-16B',),
    '1500004928': ('7-SW-11D', '7-SW-12C'), '1500004937': ('11-NW-7C',),
    '1500004938': ('11-NW-7C',), '1500004939': ('11-NW-7C',),
    '1500004985': ('11-NW-9D',), '1500004986': ('11-NW-9D',),
    '1810018589': ('7-SW-11D', '7-SW-16B'),
    '1810061752': ('7-SW-11D', '7-SW-16B'),
    '1910085685': ('6-SE-25B', '6-SE-25D'),
    '1910085686': ('6-SE-25B', '6-SE-25D'),
    '1910086770': ('6-SE-25B',), '1910088624': ('11-NW-18B',),
    '1910088625': ('11-NW-18B',), '1910088626': ('11-NW-18B',),
    '1910088666': ('6-SE-25B',),
    '1500001977': ('11-NW-24D',), '1500001978': ('11-NW-24D',),
    '1500002016': ('11-NW-24B',), '1500002017': ('11-NW-24B',),
    '1500002018': ('11-NW-24B',), '1500002019': ('11-NW-24B',),
    '1500002020': ('11-NW-24B',), '1500002021': ('11-NW-24B',),
    '1500002074': ('11-NW-14C',), '1500002075': ('11-NW-14C',),
    '1500001861': ('11-NW-14B',), '1500001862': ('11-NW-14B',),
    '1500001863': ('11-NW-14B',), '1500001864': ('11-NW-14B',),
    '1500002076': ('11-NW-13D',),
    '1500002077': ('11-NW-13D', '11-NW-14C'),
    '1500002078': ('11-NW-14C',),
    '1500002080': ('11-NW-13D',), '1500002081': ('11-NW-13D',),
    '1500002082': ('11-NW-13D',),
    '1500002090': ('11-NW-14C',),
    '1500002093': ('11-NW-14A', '11-NW-14C'),
    '1500002094': ('11-NW-14C',),
    '1500005007': ('11-NW-13D',), '1500005008': ('11-NW-13D',),
    '1810017066': ('11-NW-13B',), '1810025769': ('11-NW-14D',),
    '1500004994': ('11-NW-24B',), '1500004995': ('11-NW-24B',),
    '1500001910': ('11-NW-10C',), '1500001941': ('11-NW-10C',),
    '1500001955': ('11-NW-10A',),
}
GML_SPORT_IDS = frozenset(EXPECTED_SPORT_FRAGMENTS)
GATEBALL_IDS = frozenset({'1500001863', '1500001864'})
EXPECTED_SITE_FRAGMENTS = {
    '1503005714': ('11-NW-10D', '11-NW-15B'),
    '1503005716': ('11-NW-10B', '11-NW-10D'),
    '1503005718': ('11-NW-10B', '11-NW-5D'),
    '1503005751': ('11-NW-20D',),
    '1503005810': ('11-NE-1C', '11-NE-6A', '11-NW-10B', '11-NW-5D'),
    '1503005853': ('11-NE-6A', '11-NE-6C', '11-NE-6C', '11-NE-6C', '11-NE-6C'),
    '1503005863': ('11-NE-11A',),
    '1503005866': ('11-NE-11A', '11-NW-15B'),
    '1503005870': ('11-NE-16A',), '1503005871': ('11-NE-21A',),
    '1503005881': ('11-NE-16C',),
    '1503005901': ('11-NE-21A', '11-NE-21C'),
    '1503005939': ('11-NE-6B', '11-NE-6C', '11-NE-6D'),
    '1503005961': ('11-NE-6B',),
    '1810011761': ('6-SE-25B', '6-SE-25D'),
    '1910059822': ('11-NE-6B', '11-NE-6D'), '1910071209': ('11-SW-5B',),
    '1910064509': ('11-NW-13D', '11-NW-18B'),
    '1503000381': ('11-NW-2A', '7-SW-22C'),
    '1503005413': ('11-NW-9B', '11-NW-9D'),
    '1503000390': ('11-NW-12B', '11-NW-7A', '11-NW-7B', '11-NW-7C', '11-NW-7D', '11-NW-7D'),
    '1503005076': ('11-NW-13D', '11-NW-18B'),
    '1503000414': ('7-SW-11D', '7-SW-12C', '7-SW-16B'),
    '1910069198': ('11-NW-1A',),
    '1503000199': ('6-SE-20D', '6-SE-25B', '6-SE-25B'),
    '1910053970': ('11-NW-23D', '11-NW-23D', '11-SW-3B'),
    '1910053968': ('11-NW-23D', '11-SW-3B'),
    '1503005535': ('11-SW-4B', '11-SW-5A'),
    '1503005281': ('11-NW-24D',),
    '1810014504': ('11-NW-19D', '11-NW-19D', '11-NW-20C', '11-NW-24B', '11-NW-25A'),
    '1810044652': ('11-NW-24A', '11-NW-24B'),
    '1503005514': ('11-NW-24B', '11-NW-25A', '11-NW-25A', '11-NW-25A'),
    '1910056230': ('11-NW-18B', '11-NW-18D'),
    '1810032161': ('11-NW-18D', '11-NW-18D'),
    '1910062401': ('11-NW-18D', '11-NW-19C'),
    '1503005115': ('11-NW-14C',), '1503005152': ('11-NW-14C',),
    '1503005112': ('11-NW-13D', '11-NW-14C'),
    '1503005184': ('11-NW-14A', '11-NW-14C'),
    '1503005071': ('11-NW-13B',), '1503005077': ('11-NW-13B',),
    '1503005508': ('11-NW-9B', '11-NW-9D', '11-NW-9D', '11-NW-10C'),
    '1503005450': ('11-NW-14B', '11-NW-14D'),
    '1503005180': ('11-NW-14A',), '1503005170': ('11-NW-14A',),
    '1503005157': ('11-NW-14A',), '1503005144': ('11-NW-14A',),
    '1503005135': ('11-NW-14C',), '1503005123': ('11-NW-14C',),
    '1810015202': ('11-SW-4D',),
    '1503005628': ('11-SW-4D', '11-SW-5A', '11-SW-5B', '11-SW-5C'),
    '1503005539': ('11-NW-9D', '11-NW-9D', '11-NW-10C'),
    '1503005553': ('11-NW-10A', '11-NW-10C'),
    '1503005688': ('11-NW-10A', '11-NW-10B'),
    '1503005627': ('11-NW-10A',),
    '1503005605': ('11-NW-10A',),
    '1502005648': ('11-NW-10A', '11-NW-10C'),
}
GML_SITE_IDS = frozenset(SITES)
KOWLOON_CITY_SITES = {
    '1503005642': ('Carmel Village Street Garden', 3863.01),
    '1503005679': ('Ho Man Tin Park', 18000.86),
    '1503005683': ('Perth Street Sports Ground', 19453.47),
    '1503005701': ('Ho Man Tin East Service Reservoir Playground', 31616.44),
    '1810022853': ('Ho Man Tin East Sitting-out Area No. 1', 5104.70),
}
KOWLOON_CITY_SPORTS = {
    '1500002029': ('1503005679', 'BAC'), '1500002030': ('1503005679', 'FOF'),
    '1500004996': ('1503005679', 'BAC'),
    '1500002064': ('1503005683', 'BAC'), '1500002065': ('1503005683', 'BAC'),
    '1500002066': ('1503005683', 'FOF'), '1810060613': ('1503005683', 'RAT'),
    '1500004997': ('1503005701', 'FOF'), '1500004998': ('1503005701', 'FOF'),
}
WONG_TAI_SIN_SITES = {
    '1503006003': ('Hammer Hill Road Sports Ground', 26698.75),
    '1503005994': ('Hammer Hill Park', 7113.82),
    '1810005512': ('Po Kong Village Road Park', 95013.48),
    NAN_LIAN_SITE_ID: ('Nan Lian Garden', 35229.01),
}
WONG_TAI_SIN_LABELS_TC = {
    '1503006003': '斧山道運動場', '1503005994': '斧山公園',
    '1810005512': '蒲崗村道公園', NAN_LIAN_SITE_ID: '南蓮園池',
}
WONG_TAI_SIN_SPORTS = {
    '1810044219': ('1503006003', 'RAT'), '1810017967': ('1503006003', 'FOF'),
    '1500001624': ('1503006003', 'FOF'), '1810009262': ('1810005512', 'FOF'),
    '1810009261': ('1810005512', 'FOF'),
}
WONG_TAI_SIN_FOOTBALL_INSETS = {
    '1810017967': 1.0, '1500001624': .75, '1810009262': .3, '1810009261': .3,
}
NAN_LIAN_POND_IDS = frozenset({'1101167247', '1101167642', '1101167198', '1109262093', '1109262101', '1109262131'})
NAN_LIAN_PAVILION_IDS = frozenset({'1101124137', '1101124132', '1101124131'})
WONG_TAI_SIN_DISTRICT_SITES = {
    '1810014625': ('Lok Fu Recreation Ground', 28248.88),
    '1503005918': ('Shek Ku Lung Road Playground', 13564.01),
    '1503005915': ('Wong Tai Sin Cultural Garden', 4837.44),
    WONG_TAI_SIN_SQUARE_ID: ('Wong Tai Sin Square', 4773.07),
    '1503005950': ('Muk Lun Street Playground', 11603.35),
    '1503005949': ('Shung Ling Street Playground', 1329.09),
    '1503005974': ('Tsz Wan Shan Estate Central Playground', 22994.59),
    '1502005559': ('Tsz Wan Shan Estate Service Reservoir Playground', 16223.99),
    '1502005539': ('Wong Tai Sin Service Reservoir Playground', 4920.36),
    '1810047476': ('Tsz Wan Shan Road Playground', 2214.71),
    '1503005989': ('Lok Wah Street Playground', 5924.81),
    NGAU_CHI_WAN_SITE_ID: ('Ngau Chi Wan Park', 74084.45),
}
WONG_TAI_SIN_DISTRICT_LABELS_TC = {
    '1810014625': '樂富遊樂場', '1503005918': '石鼓壟道遊樂場',
    '1503005915': '黃大仙文化公園', WONG_TAI_SIN_SQUARE_ID: '黃大仙廣場',
    '1503005950': '睦鄰街遊樂場', '1503005949': '崇齡街遊樂場',
    '1503005974': '慈雲山邨中央遊樂場', '1502005559': '慈雲山邨配水庫遊樂場',
    '1502005539': '黃大仙配水庫遊樂場', '1810047476': '慈雲山道遊樂場', '1503005989': '樂華街遊樂場',
    NGAU_CHI_WAN_SITE_ID: '牛池灣公園',
}
WONG_TAI_SIN_DISTRICT_SPORTS = {
    '1500001918': ('1810014625', 'FOF'),
    '1500001653': ('1503005918', 'TEC'), '1500001656': ('1503005918', 'TEC'),
    '1500004965': ('1503005918', 'TEC'), '1500004966': ('1503005918', 'TEC'),
    '1500001657': ('1503005918', 'FOF'), '1500001658': ('1503005918', 'FOF'),
    '1500001659': ('1503005950', 'FOF'), '1500004967': ('1503005950', 'BAC'),
    '1500004968': ('1503005950', 'BAC'), '1500001557': ('1503005974', 'FOF'),
    '1500001558': ('1503005974', 'FOF'), '1500001559': ('1503005974', 'BAC'),
    '1500001562': ('1502005559', 'FOF'), '1500001563': ('1502005559', 'FOF'),
    '1500001564': ('1502005559', 'FOF'), '1810016043': ('1502005539', 'FOF'),
    '1810039162': ('1810047476', 'BAC'), '1810039163': ('1810047476', 'BAC'),
    '1500004951': ('1503005989', 'BAC'), '1500004952': ('1503005989', 'BAC'),
    '1810005401': (NGAU_CHI_WAN_SITE_ID, 'BAC'),
}
WONG_TAI_SIN_DISTRICT_HARD_FOOTBALL = frozenset(
    uid for uid, (_, usage) in WONG_TAI_SIN_DISTRICT_SPORTS.items() if usage == 'FOF' and uid != '1500001918')
WONG_TAI_SIN_FOLLOWUP_SITES = {
    '1503005930': ('Yan Oi Street Playground', 2433.24),
    '1503005947': ('King Fuk Street Sitting-out Area', 1033.10),
    '1503005967': ('Po Kong Village Road / Shung Wah Street Sitting-out Area', 902.39),
}
WONG_TAI_SIN_FOLLOWUP_LABELS_TC = {
    '1503005930': '仁愛街遊樂場',
    '1503005947': '景福街休憩處',
    '1503005967': '蒲崗村道／崇華街休憩處',
}
KWUN_TONG_SITES = {KWUN_TONG_SITTING_OUT_AREA: ('Kwun Tong Road Sitting-out Area', 1172.51)} if KWUN_TONG_SOURCE.is_file() else {}
KWUN_TONG_LABELS_TC = {KWUN_TONG_SITTING_OUT_AREA: '觀塘道休憩處'}
RETAINED_LAYOUT_ADDITIONS = WONG_TAI_SIN_FOLLOWUP_SITES | KWUN_TONG_SITES
NGAU_CHI_WAN_POND_IDS = frozenset({'1810003601'})
NGAU_CHI_WAN_PAVILION_IDS = frozenset({'1109261814', '1810005801', '1810005821', '1810006021', '1810006041'})
SHAM_SHUI_PO_SITES = {
    '1503005043': ('Sham Shui Po Sports Ground', 43430.52),
    '1503005065': ('Cheung Sha Wan Playground', 18006.97),
    '1503005082': ('Po On Road Playground', 9607.10),
    '1502005558': ('Lei Cheng Uk Playground', 8090.49),
    '1503005114': ('Shun Ning Road Recreation Ground', 1806.57),
    '1503005140': ('Sheung Li Uk Garden', 11177.77),
    '1503005034': ('Wing Hong Street Rest Garden', 2563.16),
    '1502005649': ('Han Garden', 4395.03),
}
SHAM_SHUI_PO_LABELS_TC = {
    '1503005043': '深水埗運動場', '1503005065': '長沙灣遊樂場', '1503005082': '保安道遊樂場',
    '1502005558': '李鄭屋遊樂場', '1503005114': '順寧道遊樂場', '1503005140': '上李屋花園',
    '1503005034': '永康街休憩花園', '1502005649': '漢花園',
}
SHAM_SHUI_PO_NETBALL_ID = '1500001818'
SHAM_SHUI_PO_SPORTS = {
    '1810060610': ('1503005043', 'RAT'), '1500001814': ('1503005043', 'FOF'),
    SHAM_SHUI_PO_NETBALL_ID: ('1503005043', 'BAC'),
    '1500001819': ('1503005043', 'BAC'), '1500001820': ('1503005043', 'BAC'),
    '1500001903': ('1503005065', 'FOF'), '1500001904': ('1503005065', 'FOF'),
    '1500001911': ('1503005065', 'BAC'), '1500001912': ('1503005065', 'BAC'),
    '1500001952': ('1503005082', 'FOF'), '1500001953': ('1503005082', 'BAC'),
    '1500001956': ('1503005082', 'BAC'), '1500001920': ('1502005558', 'FOF'),
    '1500001916': ('1503005114', 'BAC'), '1500001915': ('1503005140', 'BAC'),
    '1500001917': ('1503005140', 'BAC'),
}
# Keep the athletics track, the netball survey and two courts clipped by clearances as surfaces.
SHAM_SHUI_PO_SURFACE_ONLY = frozenset({'1810060610', SHAM_SHUI_PO_NETBALL_ID, '1500001953', '1500001916'})
SHAM_SHUI_PO_FITTINGS = {uid: entry for uid, entry in SHAM_SHUI_PO_SPORTS.items()
                        if uid not in SHAM_SHUI_PO_SURFACE_ONLY}
SHAM_SHUI_PO_HARD_FOOTBALL = frozenset(uid for uid, (_, usage) in SHAM_SHUI_PO_SPORTS.items() if usage == 'FOF')
SUPPLEMENTAL_SITE_LABELS_TC = (WONG_TAI_SIN_LABELS_TC | WONG_TAI_SIN_DISTRICT_LABELS_TC |
                               SHAM_SHUI_PO_LABELS_TC | WONG_TAI_SIN_FOLLOWUP_LABELS_TC | KWUN_TONG_LABELS_TC)
SUPPLEMENTAL_SITES = (KOWLOON_CITY_SITES | WONG_TAI_SIN_SITES | WONG_TAI_SIN_DISTRICT_SITES |
                      SHAM_SHUI_PO_SITES | RETAINED_LAYOUT_ADDITIONS)
SUPPLEMENTAL_SPORTS = KOWLOON_CITY_SPORTS | WONG_TAI_SIN_SPORTS | WONG_TAI_SIN_DISTRICT_SPORTS | SHAM_SHUI_PO_SPORTS
WONG_TAI_SIN_PATH_SITES = WONG_TAI_SIN_SITES.keys() | WONG_TAI_SIN_DISTRICT_SITES.keys() | WONG_TAI_SIN_FOLLOWUP_SITES.keys()
SITES.update({uid: name for uid, (name, _) in SUPPLEMENTAL_SITES.items()})
SITE_AREAS.update({uid: area for uid, (_, area) in SUPPLEMENTAL_SITES.items()})
# The two narrow playgrounds are bounded by their courts and entrances.
SITE_WITHOUT_FIXTURE_REQUIREMENT = SITE_WITHOUT_FIXTURE_REQUIREMENT | FIXTURE_FREE_SITES | {'1810047476', '1502005539'}
EXPECTED_SITE_IDS = frozenset(SITES)
EXPECTED_SPORTS = GML_SPORT_IDS | frozenset(SUPPLEMENTAL_SPORTS)
WESTERN_SITE_COAST = {
    '1910064509': 'west-kowloon', '1503005413': 'lai-chi-kok',
    '1503000390': 'lai-chi-kok', '1503005076': 'west-kowloon',
    '1503000414': 'tsuen-wan', '1503000381': 'kwai-chung',
    '1910069198': 'kwai-chung', '1503000199': 'tsuen-wan',
    '1810011761': 'tsuen-wan',
    '1910053970': 'west-kowloon', '1910053968': 'west-kowloon',
    '1503005535': 'west-kowloon', '1503005281': 'west-kowloon',
    '1810014504': 'west-kowloon', '1810044652': 'west-kowloon',
    '1503005514': 'west-kowloon', '1910056230': 'west-kowloon',
    '1810032161': 'west-kowloon', '1910062401': 'west-kowloon',
    '1503005115': 'west-kowloon', '1503005152': 'west-kowloon',
    '1503005112': 'west-kowloon', '1503005184': 'west-kowloon',
    '1503005071': 'west-kowloon', '1503005077': 'west-kowloon',
    '1503005450': 'west-kowloon', '1503005508': 'lai-chi-kok',
    '1503005180': 'west-kowloon',
    '1503005170': 'west-kowloon', '1503005157': 'west-kowloon',
    '1503005144': 'west-kowloon', '1503005135': 'west-kowloon',
    '1503005123': 'west-kowloon',
    '1810015202': 'west-kowloon', '1503005628': 'west-kowloon',
    '1503005539': 'lai-chi-kok', '1503005553': 'lai-chi-kok',
    '1503005627': 'lai-chi-kok', '1503005605': 'lai-chi-kok',
    '1502005648': 'lai-chi-kok'
}
WESTERN_SITE_COAST.update(dict.fromkeys(SHAM_SHUI_PO_SITES, 'lai-chi-kok'))
EASTERN_SITE_IDS = EXPECTED_SITE_IDS - WESTERN_SITE_COAST.keys()
SHEET_CACHE_EXPECTED = 230
WIP_LABEL = 'WIP Sep 2026'
FOOTBALL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/PhoneAddress.do?ftid=4'
KGV_FOOTBALL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?ftid=56'
SYCAMORE_FOOTBALL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=17&fcid=8&ftid=11'
TUNG_CHAU_REFERENCE = 'https://www.lcsd.gov.hk/en/parks/tcsp/facilities/outdoor.html'
MAPLE_STREET_REFERENCE = 'https://www.lcsd.gov.hk/en/common/images/en/doc/2020/HAB366E.pdf'
TAI_HANG_TUNG_PLAN_REFERENCE = 'https://www.lcsd.gov.hk/ls/tender/en/list/forms/LCLSQLRKSSPTHTRG202001_EN.pdf'
PERTH_FOOTBALL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=4&fcid=8&ftid=3'
HAMMER_HILL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=16&ftid=38'
PO_KONG_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=16&fcid=7&ftid=4'
SHAM_SHUI_PO_FOOTBALL_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=9&fcid=8&ftid=3'
HOI_SHAM_REFERENCE = 'https://www.lcsd.gov.hk/clpss/en/webApp/PhoneAddress.do?ftid=42'
TO_KWA_WAN_REFERENCE = 'https://www.info.gov.hk/gia/general/201306/30/P201306280790_print.htm'
SOURCE_TO_WGS84 = Transformer.from_crs(2326, 4326, always_xy=True)


def priority_boxes():
    scale_x = 111320 * math.cos(math.radians(ORIGIN[1]))
    return {uid: box(ORIGIN[0] + b[0] / scale_x, ORIGIN[1] - b[3] / 111320,
                     ORIGIN[0] + b[2] / scale_x, ORIGIN[1] - b[1] / 111320)
            for uid, b in SITE_BOUNDS.items()}


def index_polygon(geometry):
    if 'rings' in geometry:
        rings = geometry['rings']
        if not rings:
            raise ValueError('Empty iB1000 index tile geometry')
        return make_valid(Polygon(rings[0], rings[1:]))
    if all(key in geometry for key in ('xmin', 'ymin', 'xmax', 'ymax')):
        return box(geometry['xmin'], geometry['ymin'], geometry['xmax'], geometry['ymax'])
    raise ValueError('Unrecognized iB1000 index tile geometry')


def validate_index(index):
    if index.get('error') or index.get('exceededTransferLimit') or not index.get('features'):
        raise ValueError('Incomplete or empty official iB1000 index response')
    rows = []
    seen = set()
    for feature in index['features']:
        props = feature.get('attributes', {})
        tile = str(props.get('SHEETNO', '')).removeprefix('T')
        url = props.get('GML', '')
        revision = props.get('REVISIONDATE')
        geom = feature.get('geometry')
        if not tile or tile in seen or not url.startswith('https://open.hkmapservice.gov.hk/OpenData/directDownload?'):
            raise ValueError('Missing, duplicate, or unexpected official iB1000 tile row')
        if revision is None or not geom:
            raise ValueError('iB1000 index row is missing revision or whole-sheet geometry: ' + tile)
        polygon = index_polygon(geom)
        if polygon.is_empty or not polygon.is_valid:
            raise ValueError('Invalid iB1000 tile geometry: ' + tile)
        seen.add(tile)
        rows.append(dict(tile=tile, url=url, revision_date=revision, geometry=geom))
    return rows


def select_tiles(index_tiles):
    boxes = priority_boxes()
    site_union = union_all(list(boxes.values()))
    selected = []
    candidates = []
    for row in index_tiles:
        tile = index_polygon(row['geometry'])
        candidates.append(tile)
        if tile.intersects(site_union):
            selected.append(row)
    if not selected:
        raise ValueError('No complete iB1000 sheets cover the reviewed site bounds')
    coverage = union_all([index_polygon(row['geometry']) for row in selected])
    for uid, site_box in boxes.items():
        if site_box.difference(coverage).area > 1e-10:
            raise ValueError('Selected whole-sheet tiles do not cover the reviewed bounds: ' + uid)
    return sorted(selected, key=lambda row: row['tile'])


def validate_manifest(manifest):
    if manifest.get('index_url') != INDEX_URL or tuple(manifest.get('bbox_wgs84', ())) != BBOX:
        raise ValueError('Unexpected iB1000 index source or extent')
    expected_bounds = {uid: list(bounds) for uid, bounds in SITE_BOUNDS.items()}
    if manifest.get('site_bounds') != expected_bounds:
        raise ValueError('Tile manifest does not use the reviewed surveyed site bounds')
    if manifest.get('index_sha256') != INDEX_SHA256:
        raise ValueError('Tile manifest is not backed by the reviewed complete official index')
    index_sources = manifest.get('index_sources', [])
    response_path = str(INDEX_RESPONSE.relative_to(ROOT))
    matching_sources = [row for row in index_sources if row.get('kind') == 'expanded_39_site_official_index']
    if len(matching_sources) != 1 or matching_sources[0].get('path') != response_path or \
            matching_sources[0].get('sha256') != INDEX_SHA256 or matching_sources[0].get('bbox_wgs84') != list(BBOX):
        raise ValueError('Tile manifest is missing the reviewed expanded official-index response')
    response = INDEX_RESPONSE.read_bytes()
    if hashlib.sha256(response).hexdigest() != INDEX_SHA256:
        raise ValueError('The saved complete official iB1000 index response changed')
    official_rows = validate_index(json.loads(response))
    if len(official_rows) != SHEET_CACHE_EXPECTED:
        raise ValueError('The saved official iB1000 index response is incomplete')
    index_tiles = manifest.get('index_tiles')
    if (not isinstance(index_tiles, list) or len(index_tiles) != SHEET_CACHE_EXPECTED or
            len({row.get('tile') for row in index_tiles}) != SHEET_CACHE_EXPECTED):
        raise ValueError('Missing or incomplete whole-sheet iB1000 index selection')
    official_by_tile = {row['tile']: row for row in official_rows}
    for row in index_tiles:
        official = official_by_tile.get(row.get('tile'))
        if official is None or any(row.get(key) != official.get(key)
                                   for key in ('tile', 'url', 'revision_date', 'geometry')):
            raise ValueError('Cached index rows differ from the reviewed official response: ' + str(row.get('tile')))
    expected = select_tiles(official_rows)
    rows = manifest.get('tiles', [])
    names = [row.get('tile') for row in rows]
    if names != [row['tile'] for row in expected]:
        raise ValueError('Incomplete, duplicate, or unexpected whole-sheet tile selection')
    index_by_tile = official_by_tile
    for row in rows:
        source = index_by_tile[row['tile']]
        if row.get('url') != source.get('url') or row.get('revision_date') != source.get('revision_date'):
            raise ValueError('Selected tile provenance differs from official index: ' + row['tile'])
        if row.get('index_source') != matching_sources[0]['kind']:
            raise ValueError('Selected tile index vintage is inconsistent: ' + row['tile'])
        digest = row.get('sha256', '')
        if len(digest) != 64 or any(c not in '0123456789abcdef' for c in digest.lower()):
            raise ValueError('Invalid iB1000 tile SHA-256: ' + row['tile'])
    return rows


def regional_land():
    land_parts = []
    regions = []
    for path in COAST_FILES:
        data = json.loads(path.read_text())
        region = box(*data['bounds'])
        land_parts.append(make_valid(shape(data['land']).intersection(region)))
        regions.append(region)
    return union_all(land_parts), union_all(regions)


def site_land_geometries():
    east_path = ROOT / 'Data/east-kowloon-coast.json'
    east_data = json.loads(east_path.read_text())
    east_bounds = box(*east_data['bounds'])
    east_land = shape(east_data['land']).intersection(east_bounds)
    result = {uid: east_land for uid in EASTERN_SITE_IDS}
    for uid, region_name in WESTERN_SITE_COAST.items():
        path = next(path for path in COAST_FILES if path.stem == region_name + '-coast')
        data = json.loads(path.read_text())
        bounds = box(*data['bounds'])
        result[uid] = make_valid(shape(data['land']).intersection(bounds))
    network = json.loads((ROOT / 'Data/cross-harbour.json').read_text())
    ground = union_all([Polygon(triangle) for triangle in network['ground_triangles']])
    for uid in GROUND_SCOPE_SITE_IDS:
        result[uid] = ground
    return result


def fragment_counter(features, layer, id_field):
    return Counter((str(feature.get('properties', {}).get(id_field)),
                    str(feature.get('properties', {}).get('tile')))
                   for feature in features
                   if feature.get('properties', {}).get('layer') == layer)


def validate_source_fragments(source):
    raw = json.loads(source)
    if raw.get('type') != 'FeatureCollection' or not isinstance(raw.get('features'), list):
        raise AssertionError('Missing government feature collection')
    features = raw['features']
    site_features = [feature for feature in features if feature.get('properties', {}).get('layer') == 'Site']
    sport_features = [feature for feature in features
                      if feature.get('properties', {}).get('layer') == 'BuiltStructurePolygon']
    if len(site_features) + len(sport_features) != len(features) or any(
            feature.get('properties', {}).get('USAGETYPE') not in KINDS for feature in sport_features):
        raise AssertionError('Government source contains an unexpected layer or sport category')
    site_ids = {str(feature.get('properties', {}).get('SITEID')) for feature in site_features}
    sport_ids = {str(feature.get('properties', {}).get('BUILTSTRUCTUREPOLYGONID')) for feature in sport_features}
    if site_ids != GML_SITE_IDS:
        raise AssertionError(f'Raw source Site IDs differ from reviewed IDs; missing={sorted(GML_SITE_IDS-site_ids)}; unexpected={sorted(site_ids-GML_SITE_IDS)}')
    if sport_ids != GML_SPORT_IDS:
        raise AssertionError(f'Raw source sports IDs differ from reviewed IDs; missing={sorted(GML_SPORT_IDS-sport_ids)}; unexpected={sorted(sport_ids-GML_SPORT_IDS)}')
    expected_sites = Counter((site_id, tile) for site_id, tiles in EXPECTED_SITE_FRAGMENTS.items()
                             for tile in tiles)
    actual_sites = fragment_counter(features, 'Site', 'SITEID')
    if actual_sites != expected_sites:
        raise AssertionError('Raw source Site geometry differs from reviewed fragments; missing=' +
                             repr(sorted((expected_sites-actual_sites).elements())) +
                             '; unexpected=' + repr(sorted((actual_sites-expected_sites).elements())))
    expected_sports = Counter((source_id, tile) for source_id, tiles in EXPECTED_SPORT_FRAGMENTS.items()
                              for tile in tiles)
    actual_sports = fragment_counter(features, 'BuiltStructurePolygon', 'BUILTSTRUCTUREPOLYGONID')
    if actual_sports != expected_sports:
        raise AssertionError('Raw source sports differ from reviewed fragments; missing=' +
                             repr(sorted((expected_sports-actual_sports).elements())) +
                             '; unexpected=' + repr(sorted((actual_sports-expected_sports).elements())))
    if len(features) != 284:
        raise AssertionError('The reviewed source must contain exactly 284 Site and sport fragments')
    metadata = raw.get('metadata', {})
    if set(metadata.get('site_revisions', {})) != GML_SITE_IDS or \
            set(metadata.get('sports_revisions', {})) != GML_SPORT_IDS:
        raise AssertionError('Government source is missing complete Site or sports revision provenance')
    return raw


def combined_source(source):
    raw = validate_source_fragments(source)
    append_survey(raw, KOWLOON_CITY_SOURCE, KOWLOON_CITY_SITES, KOWLOON_CITY_SPORTS)
    survey = append_survey(raw, WONG_TAI_SIN_SOURCE, WONG_TAI_SIN_SITES, WONG_TAI_SIN_SPORTS)
    raw['metadata']['nan_lian_exclusions'] = survey['nan_lian_exclusions']
    survey = append_survey(raw, WONG_TAI_SIN_DISTRICT_SOURCE, WONG_TAI_SIN_DISTRICT_SITES,
                           WONG_TAI_SIN_DISTRICT_SPORTS, district_path=WONG_TAI_SIN_DISTRICT_BOUNDARY)
    raw['metadata']['ngau_chi_wan_exclusions'] = survey['ngau_chi_wan_exclusions']
    append_survey(raw, SHAM_SHUI_PO_SOURCE, SHAM_SHUI_PO_SITES, SHAM_SHUI_PO_SPORTS,
                  district_path=SHAM_SHUI_PO_DISTRICT_BOUNDARY)
    append_survey(raw, WONG_TAI_SIN_FOLLOWUP_SOURCE, WONG_TAI_SIN_FOLLOWUP_SITES, {},
                  district_path=WONG_TAI_SIN_DISTRICT_BOUNDARY, lcsd_english={'1503005947', '1503005967'})
    if KWUN_TONG_SITES:
        append_survey(raw, KWUN_TONG_SOURCE, KWUN_TONG_SITES, {}, district_path=KWUN_TONG_BOUNDARY)
    return raw


def append_survey(raw, path, expected_sites, expected_sports, *, district_path=None, lcsd_english=()):
    payload = path.read_bytes()
    survey = json.loads(payload)
    metadata = survey['metadata']
    if survey['type'] != 'FeatureCollection' or metadata['source_crs'] != 'EPSG:4326':
        raise ValueError('Expected a WGS84 survey extract: ' + path.name)
    district = None
    if district_path is not None:
        boundary = district_path.read_bytes()
        if hashlib.sha256(boundary).hexdigest() != metadata['district_boundary_sha256']:
            raise ValueError('Survey selection does not match the reviewed district boundary')
        district = shape(json.loads(boundary)['features'][0]['geometry'])
    sites, sports = {}, {}
    for feature in survey['features']:
        props = feature['properties']
        if props['STATUS'] != 'E' or not isinstance(props['LASTUPDATEDATE'], int):
            raise ValueError('Invalid survey status or revision date: ' + path.name)
        if props['layer'] == 'Site':
            target, key = sites, 'SITEID'
        elif props['layer'] == 'BuiltStructurePolygon':
            target, key = sports, 'BUILTSTRUCTUREPOLYGONID'
        else:
            raise ValueError('Unexpected survey layer: ' + path.name)
        uid = str(props[key])
        if uid in target:
            raise ValueError('Duplicate surveyed feature ID: ' + uid)
        props[key] = uid
        target[uid] = feature
    if sites.keys() != expected_sites.keys() or sports.keys() != expected_sports.keys():
        raise ValueError('Incomplete reviewed recreation survey: ' + path.name)
    labels = {str(row['site_id']): row for row in metadata['site_annotations']}
    if labels.keys() != sites.keys() or len(labels) != len(metadata['site_annotations']):
        raise ValueError('Missing surveyed site annotations: ' + path.name)
    for uid, row in labels.items():
        expected_text = 'Homantin East Sitting-out Area No.1' if uid == '1810022853' else expected_sites[uid][0]
        site = shape(sites[uid]['geometry'])
        annotations = [(row['annotation'], expected_text, 'NameEN' if uid in lcsd_english else 'TEXTSTRING')]
        if district is not None and not district.covers(site):
            raise ValueError('Reviewed recreation site leaves the district boundary: ' + uid)
        if uid in SUPPLEMENTAL_SITE_LABELS_TC:
            annotations.append((row['annotation_tc'], SUPPLEMENTAL_SITE_LABELS_TC[uid], 'TEXTSTRING'))
        for annotation, expected, field in annotations:
            text = ' '.join(annotation['properties'][field].split())
            if text != expected or not site.covers(shape(annotation['geometry'])):
                raise ValueError('Surveyed annotation no longer identifies its site: ' + uid)
    for uid, (site_id, usage) in expected_sports.items():
        feature = sports[uid]
        if feature['properties']['USAGETYPE'] != usage or \
                not source_local(sites[site_id]).covers(source_local(feature)):
            raise ValueError('Surveyed sports outline differs from its reviewed site: ' + uid)
    if NAN_LIAN_SITE_ID in sites:
        nan_lian_exclusions(metadata, source_local(sites[NAN_LIAN_SITE_ID]))
    if NGAU_CHI_WAN_SITE_ID in sites:
        ngau_chi_wan_exclusions(metadata, source_local(sites[NGAU_CHI_WAN_SITE_ID]))
    raw['features'].extend(survey['features'])
    raw['metadata']['site_revisions'].update({uid: [f['properties']['LASTUPDATEDATE']] for uid, f in sites.items()})
    raw['metadata']['sports_revisions'].update({uid: [f['properties']['LASTUPDATEDATE']] for uid, f in sports.items()})
    raw['metadata']['source_manifests'].append({'path': str(path.relative_to(ROOT)),
        'source': metadata['source'], 'sha256': hashlib.sha256(payload).hexdigest(),
        'retrieved_utc': metadata['retrieved_utc']})
    return metadata


def nan_lian_exclusions(metadata, site):
    return surveyed_landscape_exclusions(metadata['nan_lian_exclusions'], site, 'Nan Lian Garden',
                                         NAN_LIAN_POND_IDS, NAN_LIAN_PAVILION_IDS)


def ngau_chi_wan_exclusions(metadata, site):
    return surveyed_landscape_exclusions(metadata['ngau_chi_wan_exclusions'], site, 'Ngau Chi Wan Park',
                                         NGAU_CHI_WAN_POND_IDS, NGAU_CHI_WAN_PAVILION_IDS)


def surveyed_landscape_exclusions(features, site, name, pond_ids, pavilion_ids):
    exclusions = {}
    for feature in features:
        props = feature['properties']
        if props['layer'] == 'HydroPolygon' and props['HYDROPOLYGONTYPE'] == 'PON':
            uid, kind = str(props['HYDROPOLYGONID']), 'pond'
        elif props['layer'] == 'BuiltStructurePolygon' and props['USAGETYPE'] == 'PAV':
            uid, kind = str(props['BUILTSTRUCTUREPOLYGONID']), 'pavilion'
        else:
            raise ValueError('Unexpected survey exclusion type at ' + name)
        survey_polygon = shape(feature['geometry'])
        if survey_polygon.geom_type != 'Polygon' or not survey_polygon.is_valid:
            raise ValueError(f'Invalid survey polygon at {name}: {uid}')
        poly = source_local(feature)
        if uid in exclusions or props['STATUS'] != 'E' or not isinstance(props['LASTUPDATEDATE'], int) \
                or poly.is_empty or not poly.is_valid or not site.covers(poly):
            raise ValueError(f'Invalid survey exclusion at {name}: {uid}')
        exclusions[uid] = (kind, poly)
    if {uid for uid, (kind, _) in exclusions.items() if kind == 'pond'} != pond_ids or \
            {uid for uid, (kind, _) in exclusions.items() if kind == 'pavilion'} != pavilion_ids:
        raise ValueError(name + ' needs all surveyed ponds and pavilions')
    return exclusions


def ngau_chi_wan_west(site):
    platforms = geometry_polygons(site)
    if len(platforms) != 2:
        raise ValueError('Ngau Chi Wan Park should retain its separate east and west survey parts')
    return min(platforms, key=lambda platform: platform.centroid.x)


def source_ring(element):
    result = []
    for node in element.findall('.//g:posList', NS):
        values = list(map(float, node.text.split()))
        if len(values) < 6 or len(values) % 3 or not all(math.isfinite(v) for v in values):
            raise ValueError(f'Invalid iB1000 polygon ring: {len(values)} ordinates')
        points = [list(SOURCE_TO_WGS84.transform(values[i + 1], values[i]))
                  for i in range(0, len(values), 3)]
        if result:
            if math.dist(result[-1], points[0]) > 1e-8:
                raise ValueError('Disconnected iB1000 polygon ring')
            points = points[1:]
        result.extend(points)
    if len(result) < 4 or math.dist(result[0], result[-1]) > 1e-8:
        raise ValueError('Open iB1000 polygon ring')
    return result


def parse_polygon(item, tile, layer):
    props = {e.tag.split('}')[-1]: e.text for e in item if e.tag.startswith('{' + NS['f'] + '}')}
    if layer == 'Site' and props.get('SITEID') not in GML_SITE_IDS:
        return []
    if layer == 'BuiltStructurePolygon' and props.get('USAGETYPE') not in KINDS:
        return []
    if props.get('STATUS') != 'E':
        return []
    ident = props.get('SITEID' if layer == 'Site' else 'BUILTSTRUCTUREPOLYGONID')
    if not ident:
        raise ValueError('iB1000 polygon feature is missing its source identifier: ' + tile)
    features = []
    for patch in item.findall('.//g:PolygonPatch', NS):
        exterior = patch.find('g:exterior', NS)
        if exterior is None:
            raise ValueError('iB1000 polygon is missing its exterior ring: ' + ident)
        rings = [source_ring(exterior), *[source_ring(h) for h in patch.findall('g:interior', NS)]]
        if Polygon(rings[0], rings[1:]).is_empty:
            raise ValueError('Empty iB1000 source polygon: ' + ident)
        features.append({'type': 'Feature', 'properties': props | {'layer': layer, 'tile': tile},
                         'geometry': {'type': 'Polygon', 'coordinates': rings}})
    if not features:
        raise ValueError('Recognized iB1000 polygon has no PolygonPatch: ' + ident)
    return features


def parse_annotations(archive, tile):
    result = []
    for layer in ('SiteAnno', 'SubSiteAnno'):
        name = f'{tile}/Layers/Buildings/{layer}.gml'
        if name not in archive.namelist():
            continue
        doc = ET.fromstring(archive.read(name))
        if doc.tag != '{' + NS['g'] + '}FeatureCollection':
            raise ValueError('Invalid iB1000 annotation layer: ' + name)
        for member in doc.findall(f'g:featureMember/f:{layer}', NS):
            text = member.find('f:TextString', NS)
            pos = member.find('.//g:pos', NS)
            if text is None or not text.text or pos is None:
                continue
            values = list(map(float, pos.text.split()))
            if len(values) < 2 or not all(math.isfinite(v) for v in values):
                raise ValueError('Invalid iB1000 site annotation position: ' + tile)
            lon, lat = SOURCE_TO_WGS84.transform(values[1], values[0])
            props = {e.tag.split('}')[-1]: e.text for e in member if e.tag.startswith('{' + NS['f'] + '}')}
            result.append({'text': ' '.join(text.text.split()), 'tile': tile, 'layer': layer,
                           'last_updated': props.get('LASTUPDATEDATE'), 'position_wgs84': [lon, lat]})
    return result


def extract(cache, manifest_path):
    manifest = json.loads(Path(manifest_path).read_text())
    tile_rows = validate_manifest(manifest)
    found = []
    annotations = []
    for row in tile_rows:
        path = Path(cache) / (row['tile'] + '.zip')
        payload = path.read_bytes()
        if hashlib.sha256(payload).hexdigest() != row['sha256']:
            raise ValueError('Government ZIP checksum mismatch: ' + row['tile'])
        with zipfile.ZipFile(path) as archive:
            if archive.testzip() is not None:
                raise ValueError('Corrupt iB1000 archive: ' + row['tile'])
            for layer in LAYERS:
                name = f"{row['tile']}/Layers/Buildings/{layer}.gml"
                expected_fragments = EXPECTED_SITE_FRAGMENTS if layer == 'Site' else EXPECTED_SPORT_FRAGMENTS
                has_expected = any(row['tile'] in tiles for tiles in expected_fragments.values())
                if name not in archive.namelist():
                    if has_expected:
                        raise ValueError('Missing required government layer: ' + name)
                    continue
                doc = ET.fromstring(archive.read(name))
                if doc.tag != '{' + NS['g'] + '}FeatureCollection':
                    raise ValueError('Invalid government layer: ' + name)
                systems = [e.get('srsName') for e in doc.iter() if e.get('srsName')]
                if not systems or any(crs != 'EPSG:2326' for crs in systems):
                    raise ValueError('Unexpected iB1000 CRS: ' + name)
                members = doc.findall(f'g:featureMember/f:{layer}', NS)
                if not members and has_expected:
                    raise ValueError('Empty or unrecognized required government layer: ' + name)
                for item in members:
                    found.extend(parse_polygon(item, row['tile'], layer))
            annotations.extend(parse_annotations(archive, row['tile']))

    sites = defaultdict(list)
    for feature in found:
        if feature['properties']['layer'] == 'Site':
            uid = feature['properties']['SITEID']
            sites[uid].append(source_local(feature))
    if set(sites) != GML_SITE_IDS:
        raise ValueError('Incomplete source Site geometry: ' + ', '.join(sorted(GML_SITE_IDS - sites.keys())))
    land, region = regional_land()
    site_geometries = {uid: union_all(parts).intersection(land).intersection(region) for uid, parts in sites.items()}
    site_union = union_all(list(site_geometries.values()))
    source_features = [feature for feature in found if feature['properties']['layer'] == 'Site']
    for feature in found:
        if feature['properties']['layer'] != 'BuiltStructurePolygon':
            continue
        if source_local(feature).intersection(site_union).area > 1:
            source_features.append(feature)
    if not any(f['properties']['layer'] == 'BuiltStructurePolygon' for f in source_features):
        raise ValueError('The selected iB1000 sheets contain no source sports surfaces')

    site_revisions = {uid: sorted({f['properties'].get('LASTUPDATEDATE') for f in source_features
                                   if f['properties']['layer'] == 'Site' and f['properties']['SITEID'] == uid})
                      for uid in SITES if uid in GML_SITE_IDS}
    sport_revisions = {uid: sorted({f['properties'].get('LASTUPDATEDATE') for f in source_features
                                    if f['properties']['layer'] == 'BuiltStructurePolygon' and
                                    f['properties']['BUILTSTRUCTUREPOLYGONID'] == uid})
                       for uid in sorted({f['properties']['BUILTSTRUCTUREPOLYGONID'] for f in source_features
                                          if f['properties']['layer'] == 'BuiltStructurePolygon'})}
    relevant_annotations = []
    for annotation in annotations:
        point = Point(local(annotation['position_wgs84']))
        for uid, site in site_geometries.items():
            if site.covers(point):
                relevant_annotations.append(annotation | {'site': uid})
                break
    metadata = {
        'provider': 'Lands Department, HKSAR Government', 'source': INDEX_URL,
        'index_url': INDEX_URL, 'bbox_wgs84': list(BBOX),
        'retrieved_utc': manifest['retrieved_utc'], 'source_crs': 'EPSG:2326',
        'axis_order': 'GML northing,easting,height; converted to WGS84',
        'terms': SHORELINE.get('terms'), 'origin_wgs84': ORIGIN,
        'index_sha256': manifest['index_sha256'], 'index_sources': manifest.get('index_sources', []),
        'source_manifests': manifest.get('source_manifests', []),
        'tile_manifest_sha256': hashlib.sha256(Path(manifest_path).read_bytes()).hexdigest(),
        'tiles': [{k: row[k] for k in ('tile', 'url', 'revision_date', 'sha256')} |
                  {'retrieved_utc': row.get('retrieved_utc', manifest['retrieved_utc']),
                   'index_source': row.get('index_source') or 'official_index'} for row in tile_rows],
        'site_revisions': site_revisions, 'sports_revisions': sport_revisions,
        'source_annotations': relevant_annotations,
        'known_wip_annotations': [a for a in relevant_annotations if WIP_LABEL.lower() in a['text'].lower()],
        'note': 'Government Site and BuiltStructurePolygon geometries are retained from complete selected iB1000 sheets. Sports and site source dates vary; Carpenter Road has a WIP Sep 2026 source annotation. Paths, access, surface styling, planting and furniture are authored approximations.'
    }
    if not metadata['known_wip_annotations']:
        # Retain the reviewed warning if the annotation label is absent from a selected sheet.
        metadata['known_wip_annotations'] = [{'site': '1503005866', 'text': WIP_LABEL,
                                               'source': 'reviewed priority-site annotation; see selected sheet revision metadata'}]
    return encoded({'type': 'FeatureCollection', 'metadata': metadata, 'features': source_features})


def source_local(feature):
    geometry = feature['geometry']
    parts = geometry['coordinates'] if geometry['type'] == 'MultiPolygon' else [geometry['coordinates']]
    return make_valid(union_all([Polygon([local(p) for p in coords[0]],
                                        [[local(p) for p in ring] for ring in coords[1:]])
                                 for coords in parts]))


def geometry_rings(poly):
    return [list(poly.exterior.coords)[:-1], *[list(ring.coords)[:-1] for ring in poly.interiors]]


def geometry_polygons(geom):
    if geom.is_empty:
        return []
    if geom.geom_type == 'Polygon':
        return [geom]
    if hasattr(geom, 'geoms'):
        return [part for item in geom.geoms for part in geometry_polygons(item)]
    return []


def polygon_triangles(poly):
    faces = list(constrained_delaunay_triangles(poly).geoms)
    if abs(sum(face.area for face in faces) - poly.area) > .01:
        raise ValueError('Polygon triangulation lost source area')
    return [list(face.exterior.coords)[:-1] for face in faces]


def recreation_building_layout_paths():
    directory = ROOT / 'Data'
    required = ('building-layout.json', 'east-kowloon-layout.json', 'island-building-layout.json',
                'kowloon-north-layout.json', 'kwai-chung-layout.json', 'lai-chi-kok-layout.json',
                'tsuen-wan-layout.json', 'west-coast-layout.json', 'west-kowloon-layout.json')
    paths = [directory / name for name in required]
    if any(not path.is_file() for path in paths):
        raise ValueError('Recreation clearance requires the nine existing building layouts')
    for name in ('kwun-tong-layout.json', 'kwun-tong-town-layout.json'):
        path = directory / name
        if path.is_file():
            paths.append(path)
    infill = ROOT / KOWLOON_INFILL_BUILDING_INPUT
    if 'kowloon_infill' in json.loads((directory / 'cross-harbour.json').read_bytes())['metadata']:
        if not infill.is_file():
            raise FileNotFoundError('Compile the Kowloon infill building layout before refreshing recreation')
        paths.append(infill)
    return sorted(paths)


def recreation_input_names():
    paths = [*recreation_building_layout_paths(),
             ROOT / 'Data/cross-harbour.json', ROOT / 'Data/nathan-road.json',
             *COAST_FILES, ROOT / 'Data/southwest-public-spaces-source.geojson']
    return [str(path.relative_to(ROOT)) for path in paths]


def recreation_road_anchor(roads, uid):
    matches = [road for road in roads if road['id'] == uid]
    if len(matches) != 1:
        raise ValueError('Expected one surveyed recreation approach road: ' + uid)
    return matches[0]


def road_clearance_geometry(road):
    return (road['width'], road['points'], road['tunnel'], road.get('ramp', False), road.get('elevated', False))


def clearance_input_sha256(name, payload):
    # The southwest supplemental survey is source data, so retain its exact identity.
    if name == 'Data/southwest-public-spaces-source.geojson':
        return hashlib.sha256(payload).hexdigest()
    data = json.loads(payload)
    if name == 'Data/cross-harbour.json':
        geometry = (
            data['bounds'], data['ground_triangles'],
            [(road['name'] == 'LOK KWAN STREET', *road_clearance_geometry(road))
             for road in data['roads'] if not road['tunnel'] or road.get('ramp', False)],
        )
    elif name == 'Data/nathan-road.json':
        geometry = (data['road_points'],
                    [(road['name'] in WIDE, road['points']) for road in data['side_roads']])
    elif name.endswith('-coast.json'):
        land = data['land']
        # GeoJSON object order is immaterial. Retain the bundled type-first representation.
        geometry = (data['bounds'], {'type': land['type'], **dict(sorted(land.items()))})
    elif name.endswith('layout.json'):
        geometry = (
            [(building['id'] in LANDMARK_LAYOUT_IDS, building['id'] == 214665, building['rings'])
             for building in data['buildings']],
            [patch['polygon'] for patch in data['pavement_patches']],
        )
    else:
        raise ValueError('Unrecognized recreation clearance input: ' + name)
    digest = hashlib.sha256(encoded(geometry)).hexdigest()
    if name == 'Data/cross-harbour.json':
        # The legacy clearance projection omits source IDs. Verify the named
        # approach rows independently before accepting a known release digest.
        for uid in REVIEWED_RECREATION_ROAD_ANCHORS.get(digest, ()):
            anchor = recreation_road_anchor(data['roads'], uid)
            if hashlib.sha256(encoded(road_clearance_geometry(anchor))).hexdigest() != RECREATION_ROAD_ANCHOR_SHA256[uid]:
                raise ValueError('Surveyed recreation approach road differs from the reviewed geometry: ' + uid)
    return digest


def clearance_inputs_sha256(inputs):
    result = {}
    for name, expected in inputs.items():
        payload = (ROOT / name).read_bytes()
        if hashlib.sha256(payload).hexdigest() != expected:
            raise ValueError('Recreation clearance input changed: ' + name)
        result[name] = clearance_input_sha256(name, payload)
    return result


def reviewed_kwun_tong_predecessor(network):
    from import_kwun_tong_town_terrain import TOWN_KEY, restore_terrain

    marker = network['metadata'][TOWN_KEY]
    previous = restore_terrain(network, marker['terrain'])
    previous['roads'] = previous['roads'][:marker['previous_road_count']]
    if clearance_input_sha256('Data/cross-harbour.json', encoded(previous)) != KWUN_TONG_ROAD_CLEARANCE_SHA256:
        raise ValueError('Kwun Tong recreation rollback requires the reviewed predecessor road geometry')
    return previous


def safe_site_polygons(*, include_southwest_landmarks=True, kwun_tong_predecessor=False):
    layout_paths = recreation_building_layout_paths()
    buildings = []
    pavement_patches = []
    inputs = {}
    for path in layout_paths:
        inputs[str(path.relative_to(ROOT))] = hashlib.sha256(path.read_bytes()).hexdigest()
        if kwun_tong_predecessor and path.name in ('kwun-tong-town-layout.json', 'kowloon-infill-layout.json'):
            continue
        data = json.loads(path.read_text())
        buildings.extend(Polygon(b['rings'][0], b['rings'][1:]) for b in data['buildings']
                         if include_southwest_landmarks or b['id'] not in LANDMARK_LAYOUT_IDS)
        pavement_patches.extend(Polygon(p['polygon']) for p in data['pavement_patches'])
    lots = union_all(buildings)
    road_path = ROOT / 'Data/cross-harbour.json'
    inputs[str(road_path.relative_to(ROOT))] = hashlib.sha256(road_path.read_bytes()).hexdigest()
    district_roads_path = ROOT / 'Data/nathan-road.json'
    inputs[str(district_roads_path.relative_to(ROOT))] = hashlib.sha256(district_roads_path.read_bytes()).hexdigest()
    for coast_path in COAST_FILES:
        inputs[str(coast_path.relative_to(ROOT))] = hashlib.sha256(coast_path.read_bytes()).hexdigest()
    east_path = ROOT / 'Data/east-kowloon-coast.json'
    east_data = json.loads(east_path.read_text())
    east_land = shape(east_data['land'])
    east_bounds = box(*east_data['bounds'])
    roads = []
    prop_roads = []
    street_targets = []
    carriageways = []
    network = json.loads(road_path.read_text())
    if kwun_tong_predecessor:
        network = reviewed_kwun_tong_predecessor(network)
    for road in network['roads']:
        if road['tunnel'] and not road.get('ramp', False):
            continue
        line = LineString([(p[0], p[2]) for p in road['points']])
        if not line.intersects(east_bounds):
            continue
        roads.append(line.buffer(max(12, road['width']) / 2 + 3.5, join_style='mitre'))
        prop_roads.append(line.buffer(max(12, road['width']) / 2 + 8, join_style='mitre'))
        street_targets.append(line.buffer(max(12, road['width']) / 2 + 3, join_style='mitre'))
        carriageways.append(line.buffer(max(12, road['width']) / 2, join_style='mitre'))
    ground = union_all([Polygon(triangle) for triangle in network['ground_triangles']])
    bounds = network['bounds']
    width, height = bounds[2] - bounds[0], bounds[3] - bounds[1]
    resolution = min(2, 16384 / max(width, height))
    pixels_x, pixels_y = min(16384, math.ceil(width * resolution)), min(16384, math.ceil(height * resolution))
    pixel_radius = math.hypot(width / pixels_x, height / pixels_y) / 2
    paving_margin = pixel_radius + math.hypot(width / pixels_x, height / pixels_y)
    east = (union_all(roads), union_all(prop_roads), east_land.intersection(east_bounds),
            union_all(street_targets), union_all(carriageways))

    west_regions = {}
    for coast_path in COAST_FILES:
        region_name = coast_path.stem.removesuffix('-coast')
        if region_name == 'east-kowloon' or region_name not in set(WESTERN_SITE_COAST.values()):
            continue
        data = json.loads(coast_path.read_text())
        bounds = box(*data['bounds'])
        region_roads = []
        region_prop_roads = []
        region_street_targets = []
        region_carriageways = []
        for road in network['roads']:
            if road['tunnel'] and not road.get('ramp', False):
                continue
            line = LineString([(p[0], p[2]) for p in road['points']])
            regional_line = line.intersection(bounds)
            if regional_line.is_empty:
                continue
            region_roads.append(regional_line.buffer(max(12, road['width']) / 2 + 3.5, join_style='mitre'))
            region_prop_roads.append(regional_line.buffer(max(12, road['width']) / 2 + 8, join_style='mitre'))
            region_street_targets.append(regional_line.buffer(max(12, road['width']) / 2 + 3, join_style='mitre'))
            region_carriageways.append(regional_line.buffer(max(12, road['width']) / 2, join_style='mitre'))
        west_regions[region_name] = (
            union_all(region_roads), union_all(region_prop_roads),
            make_valid(shape(data['land']).intersection(bounds)),
            union_all(region_street_targets), union_all(region_carriageways))
    return (inputs, lots, *east[:2], east[2], east[3], east[4], ground, west_regions,
            union_all(pavement_patches), paving_margin)


def site_road_scope(site_id, site, region, district_roads):
    if site_id not in SIDE_ROAD_SITE_IDS:
        return region
    road_buffers, prop_buffers, target_buffers, carriageway_buffers = [], [], [], []

    def add_road(line, width):
        if line.is_empty or site.distance(line) > 250:
            return
        road_buffers.append(line.buffer(width / 2 + 3.5, quad_segs=2, join_style='mitre'))
        prop_buffers.append(line.buffer(width / 2 + 8, quad_segs=2, join_style='mitre'))
        target_buffers.append(line.buffer(width / 2 + 3, quad_segs=2, join_style='mitre'))
        carriageway_buffers.append(line.buffer(width / 2, quad_segs=2, join_style='mitre'))

    add_road(LineString(district_roads['road_points']), 20)
    for road in district_roads['side_roads']:
        add_road(LineString(road['points']), 18 if road['name'] in WIDE else 12)
    return (
        union_all([region[0], *road_buffers]),
        union_all([region[1], *prop_buffers]),
        region[2],
        union_all([region[3], *target_buffers]),
        union_all([region[4], *carriageway_buffers]),
    )


def ground_scope_region(region, east_region, ground):
    return (
        union_all([region[0], east_region[0]]),
        union_all([region[1], east_region[1]]),
        ground,
        union_all([region[3], east_region[3]]),
        union_all([region[4], east_region[4]]),
    )


def lok_kwan_street_targets(site, road_network):
    context = site.buffer(250)
    targets = []
    for road in road_network['roads']:
        if road.get('name') != 'LOK KWAN STREET' or (road['tunnel'] and not road.get('ramp', False)):
            continue
        line = LineString([(point[0], point[2]) for point in road['points']]).intersection(context)
        if not line.is_empty:
            targets.append(line.buffer(max(12, road['width']) / 2 + 3, join_style='mitre'))
    if not targets:
        raise ValueError('LOK KWAN STREET is missing from the reviewed road network')
    return union_all(targets)


def publicly_connected_path_components(paths, access, street_targets, lots, pavement_patches, paving_margin):
    if paths.is_empty or street_targets.is_empty:
        return []
    context = paths.envelope.buffer(250 + paving_margin)
    local_targets = street_targets.intersection(context)
    local_lots = lots.intersection(context)
    local_patches = pavement_patches.intersection(context)
    paved = make_valid(union_all([
        paths.buffer(paving_margin), access.buffer(paving_margin),
        local_targets.buffer(paving_margin), local_lots.buffer(3 + paving_margin),
        local_patches.buffer(paving_margin)
    ]).difference(local_lots))
    return [part for part in geometry_polygons(paved) if part.intersects(local_targets)]


def path_network(site_id, site, safe, sports, street_targets, carriageways, land, building_clearance,
                 lots, pavement_patches, paving_margin):
    blocked = sports.buffer(3.5) if not sports.is_empty else Polygon()
    free = make_valid(safe.difference(blocked))
    linework = []
    path_parts = []
    access_parts = []
    if site_id in SIT_OUT_SITE_IDS | COMPACT_PLAZA_SITE_IDS:
        # Compact surveyed plots have room for shared paving and seating on their safe ground.
        path_parts.extend(part for part in geometry_polygons(free) if part.area >= 5)
        linework.extend(LineString(ring.coords) for part in path_parts
                        for ring in (part.exterior, *part.interiors))
        sample_clearance = 1.1
        path_half_width = 1.8
    else:
        sample_clearance = 1.1
        path_half_width = 2.4 if site_id == '1503005077' else 1.8
        access_parts = []
        for part in geometry_polygons(free):
            if part.area < 80:
                continue
            inset = part.buffer(-1.5 if site_id == '1910053968' else -4, join_style='mitre')
            if inset.is_empty:
                inset = part.buffer(-1.5, join_style='mitre')
            if inset.is_empty:
                continue
            for inset_part in geometry_polygons(inset):
                if inset_part.area < 40:
                    continue
                if site_id == NAN_LIAN_SITE_ID:
                    # Reserve the landscape features and leave only a perimeter walk.
                    path_parts.append(inset_part.exterior.buffer(path_half_width, join_style='round'))
                    continue
                centre = polylabel(inset_part, tolerance=.25)
                rectangle = list(inset_part.minimum_rotated_rectangle.exterior.coords)[:4]
                edges = [(rectangle[(i + 1) % 4][0] - rectangle[i][0],
                          rectangle[(i + 1) % 4][1] - rectangle[i][1]) for i in range(4)]
                lengths = [math.hypot(*v) for v in edges]
                primary_index = max(range(4), key=lambda i: lengths[i])
                secondary_index = (primary_index + 1) % 4
                primary = edges[primary_index]
                primary_len = lengths[primary_index]
                secondary = edges[secondary_index]
                secondary_len = lengths[secondary_index]
                a = (primary[0] / primary_len, primary[1] / primary_len)
                b = (secondary[0] / secondary_len, secondary[1] / secondary_len)
                lines = [LineString([(centre.x - a[0] * primary_len, centre.y - a[1] * primary_len),
                                     (centre.x + a[0] * primary_len, centre.y + a[1] * primary_len)]),
                         LineString([(centre.x - b[0] * secondary_len, centre.y - b[1] * secondary_len),
                                     (centre.x + b[0] * secondary_len, centre.y + b[1] * secondary_len)])]
                if primary_len > 45:
                    for offset in (-primary_len / 3, primary_len / 3):
                        x, z = centre.x + a[0] * offset, centre.y + a[1] * offset
                        lines.append(LineString([(x - b[0] * secondary_len, z - b[1] * secondary_len),
                                                 (x + b[0] * secondary_len, z + b[1] * secondary_len)]))
                perimeter = inset_part.boundary
                linework.extend(lines)
                linework.extend([LineString(ring.coords) for ring in (inset_part.exterior, *inset_part.interiors)])
                path_parts.append(perimeter.buffer(path_half_width, join_style='round'))
                path_parts.extend(line.buffer(path_half_width, cap_style='round') for line in lines)
    paths = make_valid(union_all(path_parts).intersection(free)) if path_parts else Polygon()
    # Join separated loops across clear garden ground; existing public paving can serve the rest.
    parts = [part for part in geometry_polygons(paths) if part.area >= 1]
    path_samples = []
    for part in parts:
        point = polylabel(part, tolerance=.1)
        if part.boundary.distance(point) > sample_clearance:
            path_samples.append([point.x, point.y])
    while len(parts) > 1:
        candidates = sorted((parts[i].distance(parts[j]), i, j)
                            for i in range(len(parts)) for j in range(i + 1, len(parts)))
        for _, i, j in candidates:
            start, end = nearest_points(parts[i], parts[j])
            centerline = LineString([start, end])
            corridor = centerline.buffer(1.8)
            if corridor.difference(free.buffer(.01)).area > .01:
                continue
            joined = union_all([parts[i], parts[j], corridor])
            parts = [part for k, part in enumerate(parts) if k not in (i, j)] + [joined]
            linework.append(centerline)
            break
        else:
            break
    paths = union_all(parts)
    # Safe-area clipping can leave isolated scraps too narrow for a clearance-safe connectivity probe.
    retained = []
    discarded_component = False
    sampled = [Point(sample) for sample in path_samples]
    for part in geometry_polygons(paths):
        if part.area < 1:
            discarded_component = True
            continue
        if any(part.covers(sample) for sample in sampled):
            retained.append(part)
            continue
        point = polylabel(part, tolerance=.1)
        if part.boundary.distance(point) <= sample_clearance:
            discarded_component = True
            continue
        retained.append(part)
        path_samples.append([point.x, point.y])
        sampled.append(point)
    # Keep the original geometry serialization when every component is usable; re-union only
    # when clipping left a component that cannot safely retain a connectivity probe.
    if discarded_component:
        paths = union_all(retained) if retained else Polygon()

    # Connect interior paths to the existing street paving edge. The authored corridor may
    # leave the government site boundary, but it must stay on mainland land and clear buildings.
    access_reason = 'no nearby street paving'
    if site_id in REVIEWED_ACCESS_ROUTES and not paths.is_empty:
        # These reviewed sites have a clear authored route where the nearest-road segment is blocked.
        centerline = LineString(REVIEWED_ACCESS_ROUTES[site_id])
        corridor = centerline.buffer(1.8, cap_style='flat')
        reasons = []
        if centerline.length > 250:
            reasons.append(f'length={centerline.length:.2f}m exceeds 250m')
        if corridor.difference(land.buffer(.01)).area > .01:
            reasons.append('corridor leaves mainland ground')
        if corridor.intersection(building_clearance).area > .01:
            reasons.append('corridor enters building clearance')
        if corridor.intersection(carriageways).area > .01:
            reasons.append('corridor enters a carriageway')
        if corridor.intersection(blocked).area > .01:
            reasons.append('corridor enters a sports clearance')
        if corridor.intersection(paths).area <= .1:
            reasons.append('corridor misses the path component')
        if not corridor.intersects(street_targets):
            reasons.append('corridor misses existing public paving')
        if not reasons:
            access_parts.append(corridor)
            linework.append(centerline)
        else:
            access_reason = '; '.join(reasons)
    elif not paths.is_empty and not street_targets.is_empty:
        start, end = nearest_points(paths, street_targets.boundary)
        toward_street = (end.x - start.x, end.y - start.y)
        distance = math.hypot(*toward_street)
        approach_depth = .75 if site_id in SIT_OUT_SITE_IDS else 2.5
        start_inside = Point(start.x - toward_street[0] / max(distance, .01) * approach_depth,
                             start.y - toward_street[1] / max(distance, .01) * approach_depth)
        if distance < .01:
            start_inside = nearest_points(paths.buffer(-1).boundary, start)[0]
        approach = LineString([start_inside, start])
        centerline = LineString([start_inside, end])
        # Do not draw an entrance across a carriageway, seawall or building footprint.
        if centerline.length <= 250 and free.buffer(.01).covers(approach):
            corridor = centerline.buffer(1.8, cap_style='flat')
            if site_id == '1910071209':
                original_area = corridor.area
                corridor = make_valid(corridor.intersection(land))
                clipped_parts = geometry_polygons(corridor)
                retained = corridor.area / original_area if original_area else 0
                inside_land = retained >= .99 and len(clipped_parts) == 1
            else:
                inside_land = corridor.difference(land.buffer(.01)).area <= .01
            clear_buildings = corridor.intersection(building_clearance).area <= .01
            clear_carriageway = corridor.intersection(carriageways).area <= .01
            clear_sports = corridor.intersection(blocked).area <= .01
            joins_path = corridor.intersection(paths).area > .1
            joins_street = (site_id != '1910071209' or
                            corridor.intersects(street_targets))
            if inside_land and clear_buildings and clear_carriageway and clear_sports and joins_path and joins_street:
                access_parts.append(corridor)
                linework.append(centerline)
            else:
                access_reason = f'land={inside_land}, buildings={clear_buildings}, road={clear_carriageway}, sports={clear_sports}, path={joins_path}, street={joins_street}'
        else:
            access_reason = f'entrance route is {centerline.length:.1f} m or does not begin on an interior path'

    access = union_all(access_parts) if access_parts else Polygon()
    rejected_components = []
    if (site_id in WESTERN_SITE_COAST or site_id in WONG_TAI_SIN_PATH_SITES or site_id in KWUN_TONG_SITES) and not paths.is_empty:
        connected = publicly_connected_path_components(paths, access, street_targets, lots,
                                                      pavement_patches, paving_margin)
        retained = []
        extra_access = []
        for index, component in enumerate(geometry_polygons(paths)):
            if any(public.intersects(component) for public in connected):
                retained.append(component)
                continue
            reason = 'no street target'
            if not street_targets.is_empty:
                start, end = nearest_points(component, street_targets.boundary)
                toward_street = (end.x - start.x, end.y - start.y)
                distance = math.hypot(*toward_street)
                approach_depth = .75 if site_id in SIT_OUT_SITE_IDS else 2.5
                start_inside = Point(start.x - toward_street[0] / max(distance, .01) * approach_depth,
                                     start.y - toward_street[1] / max(distance, .01) * approach_depth)
                if distance < .01:
                    start_inside = nearest_points(component.buffer(-1).boundary, start)[0]
                approach = LineString([start_inside, start])
                centerline = LineString([start_inside, end])
                corridor = centerline.buffer(1.8, cap_style='flat')
                reasons = []
                if centerline.length > 250:
                    reasons.append(f'length={centerline.length:.2f}m exceeds 250m')
                if not free.buffer(.01).covers(approach):
                    reasons.append('approach leaves the safe site')
                if corridor.difference(land.buffer(.01)).area > .01:
                    reasons.append('corridor leaves mainland ground')
                if corridor.intersection(building_clearance).area > .01:
                    reasons.append('corridor enters building clearance')
                if corridor.intersection(carriageways).area > .01:
                    reasons.append('corridor enters a carriageway')
                if corridor.intersection(blocked).area > .01:
                    reasons.append('corridor enters a sports clearance')
                if corridor.intersection(component).area <= .1:
                    reasons.append('corridor misses the path component')
                if not reasons:
                    retained.append(component)
                    extra_access.append(corridor)
                    linework.append(centerline)
                    continue
                reason = '; '.join(reasons)
            rejected_components.append(dict(site=site_id, component=f'{site_id}:{index:02d}',
                                            area_m2=round(component.area, 2), reason=reason))
        if rejected_components:
            paths = union_all(retained) if retained else Polygon()
            path_samples = [sample for sample in path_samples
                            if any(part.covers(Point(sample)) for part in retained)]
            linework = [line for line in linework if line.intersects(paths)]
        if extra_access:
            access = union_all([access, *extra_access])
        connected = publicly_connected_path_components(paths, access, street_targets, lots,
                                                      pavement_patches, paving_margin)
        if any(not any(public.intersects(component) for public in connected)
               for component in geometry_polygons(paths)):
            raise ValueError(f'{site_id}: retained paths do not connect to public paving')
    if paths.is_empty or paths.area < 80:
        raise ValueError(f'{site_id}: could not create useful connected paths in source site ({paths.area:.2f} m²)')
    if access.is_empty:
        raise ValueError(f'{site_id}: could not connect site paths to existing street paving ({access_reason})')
    return paths, access, linework, path_samples, rejected_components


def football_style(site_id, source_id, source_area):
    if source_id in GATEBALL_IDS:
        return 'court', 'LCSD Tai Hang Tung Recreation Ground plan identifies this FOF outline as a gateball court.'
    if site_id == '1503005112' and source_id in {'1500002078', '1500002094'}:
        return 'court', 'LCSD lists Tung Chau Street Park five-a-side and seven-a-side football pitches as hard-surface.'
    if site_id == '1503005184' and source_id == '1500002093':
        return 'court', 'LCSD lists Maple Street Playground football pitch as hard-surface.'
    if (site_id, source_id) in {('1503005281', '1500001977'), ('1503005152', '1500002075')}:
        return 'court', 'LCSD lists the football pitch at this site as hard-surface.'
    if source_id in ('1500001948', '1500001949'):
        return 'court', 'LCSD lists two hard-surface seven-a-side pitches at Kowloon Tsai Park.'
    if source_id in ('1500001881', '1500001883', '1500001874'):
        return 'field', 'LCSD lists three turf football pitches at Kowloon Tsai Park.'
    if source_id in ('1500001702', '1500001703'):
        return 'court', 'LCSD lists five-a-side football at Hoi Sham Park.'
    if source_id == '1500002030':
        return 'court', 'LCSD identifies the Ho Man Tin Park pitch as hard-surface.'
    if source_id == '1500002066':
        return 'court', 'LCSD identifies the smaller Perth Street pitch outside the running track as hard-surface.'
    if source_id == '1500001624':
        return 'court', 'LCSD lists the small Hammer Hill pitch. Its hard finish is authored.'
    if source_id == '1810017967':
        return 'field', 'LCSD identifies the Hammer Hill athletics infield as a turf soccer pitch.'
    if source_id in {'1810009261', '1810009262'}:
        return 'field', 'LCSD identifies both Po Kong Village Road Park soccer pitches as artificial turf.'
    if source_id == '1500001918':
        return 'field', 'LCSD identifies the Lok Fu Recreation Ground pitch as artificial turf for football and hockey.'
    if source_id in WONG_TAI_SIN_DISTRICT_HARD_FOOTBALL:
        return 'court', 'LCSD lists hard-surface pitches at this playground.'
    if source_id in SHAM_SHUI_PO_HARD_FOOTBALL:
        return 'court', 'LCSD lists hard-surface pitches at this venue.'
    if source_id in ('1500001706', '1500002363', '1500001698', '1500001699', '1500001652') and source_area < 4000:
        return 'court', 'Small iB1000 FOF surfaces are styled as hard football courts; surface finish is an authored approximation.'
    return 'field', 'iB1000 FOF source geometry retained; field finish is an authored approximation.'


def sport_fitting_rectangle(poly, source_id):
    rectangle = poly.minimum_rotated_rectangle
    if poly.area / rectangle.area <= .9:
        return None
    if source_id in WONG_TAI_SIN_FOOTBALL_INSETS:
        inset = rectangle.buffer(-WONG_TAI_SIN_FOOTBALL_INSETS[source_id], join_style='mitre')
        return inset if not inset.is_empty and poly.covers(inset) else None
    if source_id in WONG_TAI_SIN_DISTRICT_SPORTS or source_id in SHAM_SHUI_PO_SPORTS:
        for margin in (0, .2, .35, .55, .8):
            inset = rectangle.buffer(-margin, join_style='mitre')
            if not inset.is_empty and poly.covers(inset):
                return inset
        return None
    kent_court = source_id == '1500001941'
    inset = rectangle.buffer(-(.5 if kent_court else .2), join_style='mitre')
    if not poly.covers(inset):
        return None
    if kent_court:
        return inset
    if source_id in KOWLOON_CITY_SPORTS and not poly.covers(rectangle):
        close_fit = rectangle.buffer(-.02, join_style='mitre')
        return close_fit if poly.covers(close_fit) else inset
    return rectangle


def trim_reservoir_paving(layout):
    site_id = '1503005701'
    garden = next(garden for garden in layout['gardens'] if garden['site'] == site_id)
    entrance = union_all([Polygon(rings[0], rings[1:]) for rings in garden['access']])
    paths = [Polygon(rings[0], rings[1:]) for rings in garden['paths']]
    # The far court-side strips are too small and disconnected from the retained paths and entry.
    detached = [path for path in paths if path.area < 80 and path.disjoint(entrance)]
    if not detached:
        return
    removed = union_all(detached)
    garden['paths'] = [rings for rings, path in zip(garden['paths'], paths) if path not in detached]
    garden['samples'] = [sample for sample in garden['samples'] if not removed.covers(Point(sample))]
    garden['paving_area_m2'] = round(union_all([entrance, *(path for path in paths if path not in detached)]).area, 2)

    xmin, zmin, xmax, zmax = removed.bounds
    layout['paving'] = [triangle for triangle in layout['paving']
                        if not (xmin <= triangle[0][0] <= xmax and zmin <= triangle[0][1] <= zmax
                                and removed.covers(Polygon(triangle).representative_point()))]
    layout['fixtures'] = [fixture for fixture in layout['fixtures']
                          if not (fixture['site'] == site_id and fixture['asset'] == 'bench' and
                                  removed.distance(Point(fixture['position'])) <= fixture['radius'] + 1.8)]
    site = next(site for site in layout['sites'] if site['id'] == site_id)
    site['fixtures'] = sum(fixture['site'] == site_id for fixture in layout['fixtures'])


def fill_followup_fixtures(site, uid, fixtures, occupied, ground, paths, access, roads):
    needed = [] if any(row['asset'] == 'bench' for row in fixtures) else ['bench']
    planting = any(row['asset'] in ('street-tree', 'banyan', 'planter') for row in fixtures)
    needed += ['planter'] * max(int(not planting), 3 - len(fixtures) - len(needed))
    if not needed:
        return

    clear = ground.difference(union_all([paths.buffer(.15), access.buffer(3.5), roads]))
    for asset in needed:
        radius, spacing = (1.05, 4) if asset == 'bench' else (1.1, 2)
        exclusions = [point.buffer(size + radius + spacing) for point, size in occupied
                      if site.distance(point) < size + radius + spacing]
        available = clear.buffer(-radius).difference(union_all(exclusions))
        parts = geometry_polygons(available)
        if not parts:
            raise ValueError('Wong Tai Sin follow-up has no clear location for a ' + asset + ': ' + uid)
        point = polylabel(max(parts, key=lambda part: part.area), tolerance=.05)
        if not clear.covers(point.buffer(radius)) or any(point.distance(other) < radius + size + spacing
                                                        for other, size in occupied):
            raise ValueError('Wong Tai Sin follow-up fixture misses its clearance: ' + uid)
        fixtures.append(dict(site=uid, asset=asset, position=[point.x, point.y], yaw=0, radius=radius, scale=1))
        occupied.append((point, radius))


def build(source, *, retained=None, kwun_tong_predecessor=False):
    raw = combined_source(source)
    inputs, lots, roads, prop_roads, land, street_targets, carriageways, ground, west_regions, \
        pavement_patches, paving_margin = safe_site_polygons(
            include_southwest_landmarks=False, kwun_tong_predecessor=kwun_tong_predecessor)
    district_roads = json.loads((ROOT / 'Data/nathan-road.json').read_text())
    road_network = json.loads((ROOT / 'Data/cross-harbour.json').read_text())
    kowloon_layout = json.loads((ROOT / 'Data/building-layout.json').read_text())
    southwest_lots = union_all([Polygon(b['rings'][0], b['rings'][1:]) for b in kowloon_layout['buildings']
                                if b['id'] in LANDMARK_LAYOUT_IDS])
    west_kowloon_layout = json.loads((ROOT / 'Data/west-kowloon-layout.json').read_text())
    tung_chau_building = next((building for building in west_kowloon_layout['buildings']
                               if building['id'] == 214665), None)
    if tung_chau_building is None:
        raise ValueError('Tung Chau Street Park building shell is missing from its layout')
    tung_chau_building_shell = make_valid(Polygon(tung_chau_building['rings'][0]))
    all_lots = lots.union(southwest_lots)
    building_clearance = lots.buffer(4)
    full_building_clearance = all_lots.buffer(4)
    east_region = (roads, prop_roads, land, street_targets, carriageways)
    site_regions = {uid: west_regions[WESTERN_SITE_COAST[uid]] if uid in WESTERN_SITE_COAST else east_region
                    for uid in SITES}
    for uid in GROUND_SCOPE_SITE_IDS:
        site_regions[uid] = ground_scope_region(site_regions[uid], east_region, ground)
    site_lands = {uid: region[2] for uid, region in site_regions.items()}
    site_parts = defaultdict(list)
    sports_parts = defaultdict(list)
    attributes = {}
    source_features = raw['features']
    for feature in source_features:
        props = feature.get('properties', {})
        if feature.get('geometry', {}).get('type') not in ('Polygon', 'MultiPolygon'):
            raise ValueError('Unexpected government source geometry')
        poly = source_local(feature)
        if poly.is_empty or not poly.is_valid:
            raise ValueError('Invalid government source polygon')
        if props.get('layer') == 'Site' and props.get('SITEID') in SITES:
            site_parts[props['SITEID']].append(poly)
        elif props.get('layer') == 'BuiltStructurePolygon' and props.get('USAGETYPE') in KINDS:
            source_id = props.get('BUILTSTRUCTUREPOLYGONID')
            if not source_id:
                raise ValueError('Sports source feature is missing its source ID')
            sports_parts[source_id].append(poly)
            attributes[source_id] = props
    sites = {uid: union_all(parts).intersection(site_lands[uid]) for uid, parts in site_parts.items()}
    if set(sites) != set(SITES):
        raise ValueError('Government source is missing one or more reviewed sites')
    for uid, site in sites.items():
        expected_area = SITE_AREAS[uid]
        if site.is_empty or not site.is_valid or abs(site.area - expected_area) > max(1, expected_area * .002):
            raise ValueError('Source site differs from reviewed bounds or mainland clipping: ' + uid)
    garden_exclusions = {
        NAN_LIAN_SITE_ID: nan_lian_exclusions(raw['metadata'], sites[NAN_LIAN_SITE_ID]),
        NGAU_CHI_WAN_SITE_ID: ngau_chi_wan_exclusions(raw['metadata'], sites[NGAU_CHI_WAN_SITE_ID]),
    }
    assignment = defaultdict(list)
    for source_id, parts in sports_parts.items():
        raw_poly = union_all(parts)
        overlaps = sorted(((raw_poly.intersection(site).area, uid) for uid, site in sites.items()), reverse=True)
        area, uid = overlaps[0]
        if area > 20:
            poly = raw_poly.intersection(site_lands[uid])
            if poly.area > 20:
                assignment[uid].append((source_id, poly, attributes[source_id]))

    retained = retained or {}
    sites_out = list(retained.get('sites', ()))
    surfaces = list(retained.get('surfaces', ()))
    sports = list(retained.get('sports', ()))
    paving = list(retained.get('paving', ()))
    fixtures = list(retained.get('fixtures', ()))
    gardens = list(retained.get('gardens', ()))
    retained_metadata = retained.get('metadata', {})
    path_component_rejections = list(retained_metadata.get('western_path_component_rejections', ()))
    wts_path_component_rejections = list(retained_metadata.get('wong_tai_sin_path_component_rejections', ()))
    global_fixture_points = [(Point(row['position']), row['radius']) for row in fixtures]
    source_sport_ids = {row['source_id'] for row in surfaces}
    clearance_by_region = {}
    retained_sites = {site['id'] for site in sites_out}
    sites_to_build = [uid for uid in RETAINED_LAYOUT_ADDITIONS if uid not in retained_sites] if retained else SITES
    for uid in sites_to_build:
        name = SITES[uid]
        site = sites[uid]
        site_regions[uid] = site_road_scope(uid, site, site_regions[uid], district_roads)
        if uid == '1503005115':
            region = site_regions[uid]
            site_regions[uid] = (*region[:3], lok_kwan_street_targets(site, road_network), region[4])
        site_roads, site_prop_roads, site_land, site_street_targets, site_carriageways = site_regions[uid]
        # A park entrance can reach 250 m beyond its site, plus paving and building clearances.
        near_landmarks = site.distance(southwest_lots) <= 256 + paving_margin
        site_lots = all_lots if near_landmarks else lots
        site_building_clearance = full_building_clearance if near_landmarks else building_clearance
        clearance_key = (near_landmarks, id(site_roads))
        if clearance_key not in clearance_by_region:
            clearance_by_region[clearance_key] = union_all([site_building_clearance, site_roads])
        safe = make_valid(site.difference(clearance_by_region[clearance_key]))
        if uid in garden_exclusions:
            # Leave one metre of clearance beyond the surveyed ponds and pavilions.
            landscape = union_all([poly for _, poly in garden_exclusions[uid].values()]).buffer(1)
            safe = safe.difference(landscape)
            site_land = site_land.difference(landscape)
        path_ground = safe
        if uid == NGAU_CHI_WAN_SITE_ID:
            # The west terraces are the leisure side. Retain the surveyed east basketball
            # court without drawing generic paths and planting across the archery platform.
            west = ngau_chi_wan_west(site)
            path_ground = safe.intersection(west)
            site_land = site_land.difference(site.difference(west))
        minimum_safe_area = 50 if uid in SIT_OUT_SITE_IDS else 100
        if safe.is_empty or safe.area < minimum_safe_area:
            raise ValueError('Building and road clearance removed the usable area: ' + uid)
        fixture_ground = (make_valid(path_ground.difference(tung_chau_building_shell))
                          if uid == '1503005112' else path_ground)
        if uid in FIXTURE_FREE_SITES:
            # Keep the composed garden, civic plaza and compact play area free of generic fixtures.
            fixture_ground = Polygon()
        site_sports = assignment[uid]
        if uid in RETAINED_LAYOUT_ADDITIONS and site_sports:
            raise ValueError('Unexpected mapped sport at a surveyed public open space: ' + uid)
        # A running track's inner ring encloses its athletics infield, not garden space.
        source_union = union_all([(union_all([Polygon(p.exterior) for p in geometry_polygons(poly)])
            if props['USAGETYPE']=='RAT' else poly).intersection(site) for _,poly,props in site_sports]) if site_sports else Polygon()
        if uid == '1910053968':
            # The promenade enters through Art Park; its direct road approach crosses a building.
            park = next(garden for garden in gardens if garden['site'] == '1910053970')
            site_street_targets = union_all([site_street_targets, *[Polygon(rings[0], rings[1:])
                for rings in park['paths']]])
        paths, access, linework, path_samples, rejected = path_network(
            uid, site, path_ground, source_union, site_street_targets, site_carriageways,
            ground if uid == '1910071209' else site_land,
            site_building_clearance, site_lots, pavement_patches, paving_margin)
        if uid in WONG_TAI_SIN_PATH_SITES:
            wts_path_component_rejections.extend(rejected)
        else:
            path_component_rejections.extend(rejected)
        sample_clearance = 1.1
        for access_part in geometry_polygons(access):
            point = polylabel(access_part, tolerance=.1)
            if access_part.boundary.distance(point) > sample_clearance:
                path_samples.append([point.x, point.y])
        if not path_samples:
            raise ValueError('Garden path lacks an interior paving-mask sample: ' + uid)
        for source_id, poly, props in site_sports:
            clipped = make_valid(poly.intersection(site).intersection(safe))
            if clipped.is_empty or clipped.area < 20:
                raise ValueError('Source sports outline was lost during safe-area clipping: ' + source_id)
            style, style_note = (football_style(uid, source_id, poly.area) if props['USAGETYPE'] == 'FOF'
                                 else (KINDS[props['USAGETYPE']], 'Source sport category from iB1000.'))
            source_sport_ids.add(source_id)
            for part in geometry_polygons(clipped):
                sample = polylabel(part, tolerance=.1)
                surfaces.append(dict(site=uid, source_id=source_id, usage=props['USAGETYPE'], kind=style,
                                     rings=geometry_rings(part), triangles=polygon_triangles(part),
                                     sample=[sample.x, sample.y]))
            # The Blender script receives only intact, source-contained rectangles.
            if props['USAGETYPE'] != 'RAT' and source_id not in SHAM_SHUI_PO_SURFACE_ONLY and \
                    clipped.symmetric_difference(poly.intersection(site)).area < .01 and site.covers(poly) and safe.covers(poly):
                fitting = sport_fitting_rectangle(poly, source_id)
                if fitting is not None:
                    coords = list(fitting.exterior.coords)[:-1]
                    if math.dist(coords[0], coords[1]) > math.dist(coords[1], coords[2]):
                        coords = coords[1:] + coords[:1]
                    center = fitting.centroid
                    axis = (coords[2][0] - coords[1][0], coords[2][1] - coords[1][1])
                    length = math.hypot(*axis)
                    if length > 1:
                        sports.append(dict(site=uid, source_id=source_id, usage=props['USAGETYPE'], kind=style,
                                           classification=style_note, center=[center.x, center.y],
                                           forward=[axis[0] / length, axis[1] / length],
                                           width=math.dist(coords[0], coords[1]), length=length))
        sport_block = source_union.buffer(4) if not source_union.is_empty else Polygon()
        planting = fixture_ground.difference(union_all([sport_block, paths.buffer(3.5), access.buffer(3.5), site_prop_roads]))
        rng = random.Random(int(uid))
        props_out = []
        xmin, zmin, xmax, zmax = site.bounds
        spacing = 13 if site.area < 30000 else 19
        jitter = min(3, spacing * .16)
        for x in range(math.ceil(xmin / spacing) * spacing, math.floor(xmax), spacing):
            for z in range(math.ceil(zmin / spacing) * spacing, math.floor(zmax), spacing):
                point = Point(x + rng.uniform(-jitter, jitter), z + rng.uniform(-jitter, jitter))
                radius = 1.6
                if planting.covers(point.buffer(radius)):
                    if any(point.distance(existing) < radius + existing_radius + 2 for existing, existing_radius in global_fixture_points):
                        continue
                    item = dict(site=uid, asset='banyan' if len(props_out) % 4 == 0 else 'street-tree',
                                position=[point.x, point.y], yaw=rng.uniform(0, math.tau), radius=radius,
                                scale=.52 if len(props_out) % 4 == 0 else .62)
                    props_out.append(item)
                    global_fixture_points.append((point, radius))

        # Benches sit off path edges with clear approach corridors and source/building/road clearance.
        for line in linework:
            for segment in (line,) if line.geom_type == 'LineString' else getattr(line, 'geoms', ()):
                if segment.length < 24:
                    continue
                for d in range(12, int(segment.length), 26):
                    centre = segment.interpolate(d)
                    before = segment.interpolate(max(0, d - 1))
                    after = segment.interpolate(min(segment.length, d + 1))
                    dx, dz = after.x - before.x, after.y - before.y
                    length = math.hypot(dx, dz)
                    if length < .01:
                        continue
                    normal = (-dz / length, dx / length)
                    for side in (-1, 1):
                        point = Point(centre.x + normal[0] * side * 3.5, centre.y + normal[1] * side * 3.5)
                        radius = 1.05
                        if not fixture_ground.covers(point.buffer(radius)) or paths.distance(point) < 1.1 or access.distance(point) < 2.5:
                            continue
                        if source_union.distance(point) < 5 or prop_roads.distance(point) < radius:
                            continue
                        if any(point.distance(existing) < radius + existing_radius + 4 for existing, existing_radius in global_fixture_points):
                            continue
                        item = dict(site=uid, asset='bench', position=[point.x, point.y],
                                    yaw=math.atan2(-dx, -dz), radius=radius, scale=1)
                        props_out.append(item)
                        global_fixture_points.append((point, radius))
                        break

        if not any(f['asset'] in ('street-tree', 'banyan') for f in props_out):
            # Narrow court-side beds can miss the tree grid; fit a planter to usable planting ground.
            for part in geometry_polygons(planting):
                point = polylabel(part, tolerance=.1)
                radius = 1.1
                if not part.covers(point.buffer(radius)):
                    continue
                if any(point.distance(existing) < radius + existing_radius + 2 for existing, existing_radius in global_fixture_points):
                    continue
                props_out.append(dict(site=uid, asset='planter', position=[point.x, point.y], yaw=0,
                                      radius=radius, scale=1))
                global_fixture_points.append((point, radius))
                break
        if uid in SHAM_SHUI_PO_PLANTERS:
            position, path_clearance = SHAM_SHUI_PO_PLANTERS[uid]
            point = Point(position)
            radius = 1.1
            if not fixture_ground.covers(point.buffer(radius)) or \
                    paths.distance(point) < radius + path_clearance or access.distance(point) < radius + 3.5 or \
                    sport_block.distance(point) < radius or site_prop_roads.distance(point) < radius or any(
                        point.distance(other) < radius + other_radius + 2
                        for other, other_radius in global_fixture_points):
                raise ValueError('Reviewed planter no longer fits its clear ground: ' + uid)
            props_out.append(dict(site=uid, asset='planter', position=list(position), yaw=0, radius=radius, scale=1))
            global_fixture_points.append((point, radius))
        if uid in WONG_TAI_SIN_FOLLOWUP_SITES:
            fill_followup_fixtures(site, uid, props_out, global_fixture_points,
                                  fixture_ground, paths, access, site_prop_roads)
        if uid in SIT_OUT_SITE_IDS and not any(f['asset'] == 'bench' for f in props_out):
            position, scale = SIT_OUT_BENCH_POSITIONS[uid]
            point = Point(position)
            radius = 1.05 * scale
            if not paths.covers(point.buffer(radius)):
                raise ValueError('Sitting-out bench does not fit on the existing paved area: ' + uid)
            if any(point.distance(Point(sample)) < (3.0 if scale == 1 else 2.7)
                   for sample in path_samples):
                raise ValueError('Sitting-out bench is too close to its paving probe: ' + uid)
            if access.distance(point) < (2.15 if scale == 1 else radius + .75):
                raise ValueError('Sitting-out bench blocks its entrance clearance: ' + uid)
            if any(point.distance(existing) < radius + existing_radius + 4
                   for existing, existing_radius in global_fixture_points):
                raise ValueError('Sitting-out bench overlaps another fixture: ' + uid)
            props_out.append(dict(site=uid, asset='bench', position=list(position),
                                  yaw=0, radius=radius, scale=scale))
            global_fixture_points.append((point, radius))
        if uid in COMPACT_PLAZA_SITE_IDS:
            # Fit furniture only where the paved ground can still support a walking ring.
            # Dorset's street buffers overlap the plot. The site clearance already reserves
            # 3.5 m beyond each surface carriageway, enough for compact seating here.
            compact_road_clearance = site_roads if uid == '1502005648' else site_prop_roads
            candidates = []
            for part in geometry_polygons(paths):
                boundary = LineString(part.exterior.coords)
                centre = part.representative_point()
                for distance_along in range(1, int(boundary.length), 2):
                    edge = boundary.interpolate(distance_along)
                    dx, dz = centre.x - edge.x, centre.y - edge.y
                    length = math.hypot(dx, dz)
                    if length < .01:
                        continue
                    direction = (dx / length, dz / length)
                    for inset in (2, 3, 4, 5, 6):
                        candidates.append(Point(edge.x + direction[0] * inset,
                                                edge.y + direction[1] * inset))
            for asset, radius, minimum_distance in (('bench', 1.05, 3),
                                                     ('planter', 1.1, 2.5),
                                                     ('planter', 1.1, 2.5)):
                placed = False
                for point in candidates:
                    if not fixture_ground.covers(point.buffer(radius)) or not paths.covers(
                            point.buffer(radius + (.4 if asset == 'bench' else 0))):
                        continue
                    if any(point.distance(Point(sample)) < minimum_distance for sample in path_samples):
                        continue
                    if access.distance(point) < 2.15 or compact_road_clearance.distance(point) < radius:
                        continue
                    separation = 4 if asset == 'bench' else 2
                    if any(point.distance(existing) < radius + existing_radius + separation
                           for existing, existing_radius in global_fixture_points):
                        continue
                    item = dict(site=uid, asset=asset, position=[point.x, point.y], yaw=0,
                                radius=radius, scale=1)
                    props_out.append(item)
                    global_fixture_points.append((point, radius))
                    placed = True
                    break
                if not placed:
                    raise ValueError('Compact plaza could not fit its bench and planting safely: ' + uid)
        if uid not in SITE_WITHOUT_FIXTURE_REQUIREMENT and (
                len(props_out) < 3 or not any(f['asset'] in ('street-tree', 'banyan', 'planter') for f in props_out)):
            raise ValueError('Site has too few clear planting or furniture fixtures: ' + uid)
        fixtures.extend(props_out)
        paved = make_valid(union_all([paths, access]))
        for part in geometry_polygons(paved):
            paving.extend(polygon_triangles(part))
        path_rings = [geometry_rings(part) for part in geometry_polygons(paths)]
        access_rings = [geometry_rings(part) for part in geometry_polygons(access)]
        garden = dict(site=uid, rings=[geometry_rings(part) for part in geometry_polygons(site)],
                      paths=path_rings, access=access_rings, samples=path_samples,
                      paving_area_m2=round(paved.area, 2))
        if uid in garden_exclusions:
            garden['exclusions'] = [{'source_id': source_id, 'kind': kind,
                                     'rings': geometry_rings(poly)}
                                    for source_id, (kind, poly) in garden_exclusions[uid].items()]
        gardens.append(garden)
        sites_out.append(dict(id=uid, name=name, source_area_m2=round(site.area, 2),
                              bounds=list(site.bounds), fixtures=len(props_out)))

    expected_gardens = len(retained['gardens']) + len(sites_to_build) if retained else len(SITES)
    if len(gardens) != expected_gardens or len({s['source_id'] for s in sports}) != len(sports):
        raise ValueError('Every reviewed site must have one garden and unique sports fittings')
    if not WONG_TAI_SIN_FOOTBALL_INSETS.keys() <= {s['source_id'] for s in sports}:
        raise ValueError('Wong Tai Sin lost an intact surveyed pitch fitting')
    validate_wong_tai_sin_district_fittings(sports)
    validate_sham_shui_po_fittings(sports)
    surface_shapes = [Polygon(s['rings'][0], s['rings'][1:]) for s in surfaces]
    for item, poly in zip(surfaces, surface_shapes):
        if poly.intersection(all_lots).area > .01 or poly.intersection(site_regions[item['site']][0]).area > .01:
            raise ValueError('Source sports surface overlaps a building or road: ' + item['source_id'])
    minimum_fixtures = 3 * (len(SITES) - len(SITE_WITHOUT_FIXTURE_REQUIREMENT & SITES.keys()))
    if source_sport_ids != EXPECTED_SPORTS or len(surfaces) < len(EXPECTED_SPORTS) or \
            len(fixtures) < minimum_fixtures or not paving:
        raise ValueError('East recreation source geometry or authored details are incomplete')
    all_x = [site['bounds'][i] for site in sites_out for i in (0, 2)]
    all_z = [site['bounds'][i] for site in sites_out for i in (1, 3)]
    min_x, min_z = math.floor(min(all_x)), math.floor(min(all_z))
    max_x, max_z = math.ceil(max(all_x)), math.ceil(max(all_z))
    classification = {
        'note': 'Government iB1000 outlines are retained. Surface finish is game styling; gateball outlines receive simple court markings, small football outlines are styled as hard courts, and identified turf fields remain fields.',
        'references': [HOI_SHAM_REFERENCE, TO_KWA_WAN_REFERENCE, FOOTBALL_REFERENCE,
                       KGV_FOOTBALL_REFERENCE, SYCAMORE_FOOTBALL_REFERENCE,
                       TUNG_CHAU_REFERENCE, MAPLE_STREET_REFERENCE,
                       TAI_HANG_TUNG_PLAN_REFERENCE, PERTH_FOOTBALL_REFERENCE, HAMMER_HILL_REFERENCE,
                       PO_KONG_REFERENCE, SHAM_SHUI_PO_FOOTBALL_REFERENCE],
        'hard_football_ids': ['1500001702', '1500001703', '1500001706', '1500002363',
                             '1500001698', '1500001699', '1500001652', '1500001948', '1500001949',
                             '1500001977', '1500002075', '1500002078', '1500002094', '1500002093',
                             '1500002030', '1500002066', '1500001624', *sorted(WONG_TAI_SIN_DISTRICT_HARD_FOOTBALL),
                             *sorted(SHAM_SHUI_PO_HARD_FOOTBALL)],
        'turf_football_ids': ['1500001881', '1500001883', '1500001874', '1810017967', '1810009261', '1810009262',
                              '1500001918'],
        'gateball_ids': sorted(GATEBALL_IDS),
        'sham_shui_po_surface_only_ids': sorted(SHAM_SHUI_PO_SURFACE_ONLY),
    }
    source_metadata = raw['metadata']
    metadata = dict(provider=source_metadata['provider'], source=source_metadata['source'],
                    retrieved_utc=raw['metadata']['retrieved_utc'], source_sha256=hashlib.sha256(source).hexdigest(),
                    inputs_sha256=inputs, origin_wgs84=ORIGIN, source_revisions=raw['metadata']['site_revisions'],
                    sports_revisions=raw['metadata']['sports_revisions'],
                    index_url=source_metadata['index_url'], bbox_wgs84=source_metadata['bbox_wgs84'],
                    index_sha256=source_metadata['index_sha256'], index_sources=source_metadata['index_sources'],
                    tile_manifest_sha256=source_metadata['tile_manifest_sha256'],
                    source_manifests=source_metadata['source_manifests'], source_tiles=source_metadata['tiles'],
                    source_feature_count=len(raw['features']),
                    source_site_fragment_count=sum(len(tiles) for tiles in EXPECTED_SITE_FRAGMENTS.values()) + len(SUPPLEMENTAL_SITES),
                    source_sport_fragment_count=sum(len(tiles) for tiles in EXPECTED_SPORT_FRAGMENTS.values()) + len(SUPPLEMENTAL_SPORTS),
                    known_wip_annotations=raw['metadata']['known_wip_annotations'],
                    western_path_component_rejections=path_component_rejections,
                    wong_tai_sin_path_component_rejections=wts_path_component_rejections,
                    source_classification=classification,
                    note='Source-bounded Kowloon and western New Territories open spaces. The Kowloon City, Wong Tai Sin and Sham Shui Po supplements come from CEDD’s iB1000 service. Salisbury Garden and Tsim Sha Tsui Promenade are scoped to current shared ground support. Source sports are clipped clear of current building layouts and roads. Paths, access, paving, planting, benches, planters and surface finish are authored approximations. Nan Lian Garden reserves surveyed ponds and pavilions. Source dates do not establish current access or venue status.')
    output = {'metadata': metadata, 'bounds': [min_x, min_z, max_x - min_x, max_z - min_z],
              'sites': sites_out, 'surfaces': surfaces, 'paving': paving, 'fixtures': fixtures,
              'sports': sports, 'gardens': gardens, 'play_areas': []}
    southwest_source = ROOT / 'Data/southwest-public-spaces-source.geojson'
    if retained:
        inputs[str(southwest_source.relative_to(ROOT))] = hashlib.sha256(southwest_source.read_bytes()).hexdigest()
        metadata['supplemental_site_source'] = retained_metadata['supplemental_site_source']
    else:
        from import_southwest_public_spaces import add_southwest_public_spaces
        add_southwest_public_spaces(
            output, southwest_source, ground=ground, lots=all_lots,
            road_hard=west_regions['west-kowloon'][0],
            street_targets=west_regions['west-kowloon'][3],
            district_roads=district_roads, inputs_sha256=inputs)
        trim_reservoir_paving(output)
    metadata['clearance_inputs_sha256'] = clearance_inputs_sha256(inputs)
    if retained:
        metadata[STONECUTTERS_BASELINE_CLEARANCE_KEY] = STONECUTTERS_BASELINE_CLEARANCE_SHA256
        validate_followup_append(output, retained)
    return encoded(output)


def validate_survey_fittings(sports, sites, fittings, district, *, surface_only=()):
    expected = Counter((uid, site, usage) for uid, (site, usage) in fittings.items())
    actual = Counter((fitting['source_id'], fitting['site'], fitting['usage'])
                     for fitting in sports if fitting['source_id'] in fittings
                     or fitting['source_id'] in surface_only or fitting['site'] in sites)
    if actual != expected:
        differences = (expected - actual) + (actual - expected)
        affected_ids = sorted({uid for uid, _, _ in differences})
        raise ValueError(district + ' sport fittings differ from the reviewed sites or usages: '
                         + ', '.join(affected_ids))


def validate_wong_tai_sin_district_fittings(sports):
    validate_survey_fittings(sports, WONG_TAI_SIN_DISTRICT_SITES, WONG_TAI_SIN_DISTRICT_SPORTS,
                             'Wong Tai Sin district')


def validate_sham_shui_po_fittings(sports):
    validate_survey_fittings(sports, SHAM_SHUI_PO_SITES, SHAM_SHUI_PO_FITTINGS, 'Sham Shui Po',
                             surface_only=SHAM_SHUI_PO_SURFACE_ONLY)


def validate_layout(source, target):
    from import_southwest_public_spaces import SITE_NAMES, validate_southwest_public_spaces

    raw = combined_source(source)
    data = json.loads(target)
    if data['metadata'].get('source_sha256') != hashlib.sha256(source).hexdigest():
        raise AssertionError('Derived open spaces do not match the primary government survey')
    if data['metadata'].get('source_manifests') != raw['metadata']['source_manifests']:
        raise AssertionError('Derived open spaces do not match their supplemental survey provenance')
    if (data['metadata'].get('source_revisions') != raw['metadata']['site_revisions'] or
            data['metadata'].get('sports_revisions') != raw['metadata']['sports_revisions']):
        raise AssertionError('Derived open spaces do not match their survey revisions')
    layout_sports = {str(surface.get('source_id')) for surface in data.get('surfaces', [])}
    if layout_sports != EXPECTED_SPORTS:
        raise AssertionError(f'Derived surfaces differ from reviewed source IDs; missing={sorted(EXPECTED_SPORTS-layout_sports)}; unexpected={sorted(layout_sports-EXPECTED_SPORTS)}')
    validate_wong_tai_sin_district_fittings(data['sports'])
    validate_sham_shui_po_fittings(data['sports'])
    reviewed_sites = EXPECTED_SITE_IDS | SITE_NAMES.keys()
    if {s['id'] for s in data.get('sites', [])} != reviewed_sites or len(data['sites']) != len(reviewed_sites):
        raise AssertionError('Expected all reviewed open spaces and both southwest waterfront sites')
    if data.get('play_areas') != [] or len(data['gardens']) != len(reviewed_sites) or {g['site'] for g in data['gardens']} != reviewed_sites:
        raise AssertionError('Unexpected authored play areas or duplicate garden IDs')
    minimum_fixtures = 3 * (len(SITES) - len(SITE_WITHOUT_FIXTURE_REQUIREMENT & SITES.keys()))
    if len(data.get('surfaces', [])) < len(EXPECTED_SPORTS) or len(data.get('fixtures', [])) < minimum_fixtures:
        raise AssertionError('Missing source sports or authored garden details')
    expected_source = defaultdict(list)
    for feature in raw.get('features', []):
        props = feature['properties']
        if props.get('layer') == 'Site':
            expected_source[props['SITEID']].append(source_local(feature))
    if set(expected_source) != set(SITES):
        raise AssertionError('Source GeoJSON is missing a complete site boundary')
    inputs = data.get('metadata', {}).get('inputs_sha256', {})
    if set(inputs) != set(recreation_input_names()):
        raise AssertionError('All loaded building layouts, current roads and coastal land inputs must be hashed')
    clearance = data['metadata'].get('clearance_inputs_sha256')
    actual_clearance = clearance_inputs_sha256(inputs)
    require_reviewed_kwun_tong_inputs(actual_clearance)
    if (clearance is not None or KOWLOON_INFILL_BUILDING_INPUT in actual_clearance) and clearance != actual_clearance:
        raise AssertionError('Derived open spaces do not match their clearance geometry inputs')
    if not data['metadata'].get('known_wip_annotations'):
        raise AssertionError('Known Carpenter Road WIP annotation was lost')

    def polygons(rings_list):
        return union_all([Polygon(rings[0], rings[1:]) for rings in rings_list])

    land_by_site = site_land_geometries()
    source_sites = {uid: union_all(parts).intersection(land_by_site[uid]) for uid, parts in expected_source.items()}
    gardens = {g['site']: g for g in data['gardens']}
    landscape_extractors = {NAN_LIAN_SITE_ID: nan_lian_exclusions, NGAU_CHI_WAN_SITE_ID: ngau_chi_wan_exclusions}
    for site_id, extract_landscape in landscape_extractors.items():
        source_exclusions = extract_landscape(raw['metadata'], source_sites[site_id])
        garden = gardens[site_id]
        expected_exclusions = [{'source_id': uid, 'kind': kind, 'rings': geometry_rings(poly)}
                               for uid, (kind, poly) in source_exclusions.items()]
        if encoded(garden.get('exclusions')) != encoded(expected_exclusions):
            raise AssertionError(SITES[site_id] + ' clearance differs from the source survey')
        landscape = union_all([poly for _, poly in source_exclusions.values()])
        if landscape.intersection(polygons(garden['paths'] + garden['access'])).area > .01 or any(
                landscape.intersects(Point(f['position']).buffer(f['radius']))
                for f in data['fixtures'] if f['site'] == site_id):
            raise AssertionError(SITES[site_id] + ' paving or fixtures enter surveyed landscape features')
    if any(f['site'] in FIXTURE_FREE_SITES for f in data['fixtures']):
        raise AssertionError('Reviewed clear recreation space contains generic fixtures')
    ngau_west = ngau_chi_wan_west(source_sites[NGAU_CHI_WAN_SITE_ID])
    if polygons(gardens[NGAU_CHI_WAN_SITE_ID]['paths']).difference(ngau_west).area > .01 or any(
            not ngau_west.covers(Point(f['position']).buffer(f['radius']))
            for f in data['fixtures'] if f['site'] == NGAU_CHI_WAN_SITE_ID):
        raise AssertionError('Ngau Chi Wan Park generic paths and fixtures must stay on the west platforms')
    surface_ids = [s['source_id'] for s in data['surfaces']]
    sport_ids = [s['source_id'] for s in data['sports']]
    if len(set(sport_ids)) != len(sport_ids):
        raise AssertionError('A source sport outline is fitted more than once')
    if not WONG_TAI_SIN_FOOTBALL_INSETS.keys() <= set(sport_ids):
        raise AssertionError('Missing Wong Tai Sin fitted pitch geometry')
    for uid in SITES:
        garden = gardens[uid]
        site = polygons(garden['rings'])
        if site.symmetric_difference(source_sites[uid]).area > .02:
            raise AssertionError(uid + ': source site geometry differs from retained iB1000')
        paths = polygons(garden['paths'])
        access = polygons(garden['access']) if garden['access'] else Polygon()
        paved = union_all([paths, access])
        if paths.area < 80 or paths.difference(site).area > .01 or garden['paving_area_m2'] != round(paved.area, 2):
            raise AssertionError(uid + ': missing source-bounded interior paving')
        sample_clearance = 1.1
        if not garden['samples'] or any(not paved.covers(Point(sample)) or paved.boundary.distance(Point(sample)) <= sample_clearance for sample in garden['samples']):
            raise AssertionError(uid + ': paving samples are too close to a path edge')
        for part in geometry_polygons(paved):
            if part.area >= 1 and not any(part.covers(Point(sample)) for sample in garden['samples']):
                raise AssertionError(uid + ': retained paving component has no connectivity probe')
        if access.is_empty or access.intersection(paths).area < .1:
            raise AssertionError(uid + ': missing connected site access polygons')
        if uid in SIT_OUT_SITE_IDS and not any(f['site'] == uid and f['asset'] == 'bench'
                                               for f in data['fixtures']):
            raise AssertionError(uid + ': sitting-out area bench missing')
        if uid in SIT_OUT_SITE_IDS:
            position, scale = SIT_OUT_BENCH_POSITIONS[uid]
            bench = next(f for f in data['fixtures'] if f['site'] == uid and f['asset'] == 'bench')
            point = Point(position)
            radius = 1.05 * scale
            if bench['position'] != list(position) or bench['radius'] != radius or bench['scale'] != scale:
                raise AssertionError(uid + ': authored sitting-out bench position or size changed')
            if not paths.covers(point.buffer(radius)) or any(
                    point.distance(Point(sample)) < (3.0 if scale == 1 else 2.7)
                    for sample in garden['samples']) or \
                    access.distance(point) < (2.15 if scale == 1 else radius + .75):
                raise AssertionError(uid + ': sitting-out bench blocks a paving probe or entrance')
        if uid in COMPACT_PLAZA_SITE_IDS:
            fixtures = [fixture for fixture in data['fixtures'] if fixture['site'] == uid]
            benches = [fixture for fixture in fixtures if fixture['asset'] == 'bench']
            planters = [fixture for fixture in fixtures if fixture['asset'] == 'planter']
            if len(benches) != 1 or len(planters) < 2:
                raise AssertionError(uid + ': compact plaza needs one bench and two planters')
            point = Point(benches[0]['position'])
            walk_ring = point.buffer(benches[0]['radius'] + .4).boundary
            if not paths.covers(walk_ring) or any(point.distance(Point(sample)) < 3
                                                  for sample in garden['samples']) or \
                    access.distance(point) < 2.15:
                raise AssertionError(uid + ': compact-plaza bench lacks clear surrounding walk and entrance')
        if uid in SITE_WITHOUT_FIXTURE_REQUIREMENT:
            continue
        if len([f for f in data['fixtures'] if f['site'] == uid]) < 3:
            raise AssertionError(uid + ': useful garden fixtures missing')
        if not any(f['site'] == uid and f['asset'] == 'bench' for f in data['fixtures']):
            raise AssertionError(uid + ': bench missing')
        if not any(f['site'] == uid and f['asset'] in ('street-tree', 'banyan', 'planter') for f in data['fixtures']):
            raise AssertionError(uid + ': planting missing')
    for source_id in set(surface_ids):
        patches = [Polygon(s['rings'][0], s['rings'][1:]) for s in data['surfaces'] if s['source_id'] == source_id]
        if sum(p.area for p in patches)-union_all(patches).area > .01:
            raise AssertionError('A government sports surface is duplicated: ' + source_id)
    _, lots, _, _, _, _, _, ground, west_regions, _, _ = safe_site_polygons()
    roads, _, _, street_targets, _ = west_regions['west-kowloon']
    validate_southwest_public_spaces(data, ROOT / 'Data/southwest-public-spaces-source.geojson', ground, lots, roads, street_targets)
    site_fragments = sum(len(tiles) for tiles in EXPECTED_SITE_FRAGMENTS.values()) + len(SUPPLEMENTAL_SITES)
    sport_fragments = sum(len(tiles) for tiles in EXPECTED_SPORT_FRAGMENTS.values()) + len(SUPPLEMENTAL_SPORTS)
    print(f'ANTILA_EAST_OPEN_SPACE_DATA_OK: {len(data["sites"])} government sites; '
          f'{site_fragments} Site fragments; {len(EXPECTED_SPORTS)} source sports across {sport_fragments} sheet fragments; '
          f'{len(data["surfaces"])} rendered surfaces; {len(data["sports"])} intact rectangle fittings; '
          f'{len(data["fixtures"])} authored fixtures')
    return actual_clearance


def preserve_unchanged_park_layouts(layout, previous_layout):
    current=json.loads(layout)
    previous=json.loads(previous_layout)
    old_sites={site['id']:site for site in previous['sites']}
    new_sites={site['id']:site for site in current['sites']}
    old_gardens={garden['site']:garden for garden in previous['gardens']}
    new_gardens={garden['site']:garden for garden in current['gardens']}
    old_fixtures=defaultdict(list)
    new_fixtures=defaultdict(list)
    for fixture in previous['fixtures']:
        old_fixtures[fixture['site']].append(fixture)
    for fixture in current['fixtures']:
        new_fixtures[fixture['site']].append(fixture)

    def garden_geometry(garden,field):
        return union_all([Polygon(rings[0],rings[1:]) for rings in garden[field]])

    unchanged_sites=set()
    for uid in old_gardens.keys() & new_gardens.keys():
        if not new_fixtures[uid] or len(old_fixtures[uid]) != old_sites[uid]['fixtures']:
            continue
        if not all(old_sites[uid][field]==new_sites[uid][field]
                   for field in ('id','name','bounds','source_area_m2')):
            continue
        old_garden,new_garden=old_gardens[uid],new_gardens[uid]
        if not all(garden_geometry(old_garden,field).symmetric_difference(
                   garden_geometry(new_garden,field)).area<=.01
                   for field in ('rings','paths','access')):
            continue
        paved=union_all([garden_geometry(new_garden,'paths'),
                         garden_geometry(new_garden,'access')])
        samples=[Point(sample) for sample in new_garden['samples']]
        if not samples or any(not paved.covers(sample) or
                              paved.boundary.distance(sample)<=1.1 for sample in samples):
            continue
        if any(not any(part.covers(sample) for sample in samples)
               for part in geometry_polygons(paved) if part.area>=1):
            continue
        unchanged_sites.add(uid)

    # Keep fresh garden data, including source exclusions and the latest connectivity samples.
    for uid in unchanged_sites:
        new_sites[uid]['fixtures'] = len(old_fixtures[uid])
    current['fixtures']=[fixture for site in current['sites']
                         for fixture in (old_fixtures if site['id'] in unchanged_sites else
                                         new_fixtures)[site['id']]]
    if sum(site['fixtures'] for site in current['sites'])!=len(current['fixtures']):
        raise ValueError('Preserved site fixture counts do not match the fixture records')
    return encoded(current)


def sham_shui_po_append_preserves_fixture_clearance(current, previous):
    sources = current['metadata']['source_manifests']
    previous_sources = previous.get('metadata', {}).get('source_manifests')
    if not sources or previous_sources != sources[:-1] or \
            sources[-1]['path'] != str(SHAM_SHUI_PO_SOURCE.relative_to(ROOT)):
        return False
    old_sites = {garden['site'] for garden in previous['gardens']}
    current_sites = {garden['site'] for garden in current['gardens']}
    if old_sites & SHAM_SHUI_PO_SITES.keys() or current_sites != old_sites | SHAM_SHUI_PO_SITES.keys():
        return False

    # All new playing surfaces and fixtures stay inside the site shells. Include
    # every authored access polygon and keep the existing 4 m fixture separation.
    added_ground = union_all([Polygon(rings[0], rings[1:])
                              for garden in current['gardens'] if garden['site'] in SHAM_SHUI_PO_SITES
                              for field in ('rings', 'access') for rings in garden[field]]).buffer(4)
    return all(added_ground.distance(Point(fixture['position'])) >= fixture['radius']
               for fixture in previous['fixtures'])


def recreation_body_sha256(layout):
    content = {key: value for key, value in layout.items() if key != 'metadata'}
    return hashlib.sha256(encoded(content)).hexdigest()


def matches_reviewed_stonecutters_layout(layout, *, tai_hom=False):
    expected = TAI_HOM_RECREATION_BODY_SHA256 if tai_hom else STONECUTTERS_RECREATION_BODY_SHA256
    return recreation_body_sha256(layout) == expected


def recreation_layout_prefix(layout, counts):
    return {**layout, **{key: layout[key][:count] for key, count in counts.items()}}


def reviewed_stonecutters_base(layout, *, tai_hom=False):
    counts = dict(STONECUTTERS_LAYOUT_COUNTS)
    if tai_hom:
        counts['paving'] += 3  # Two clipped triangles become five.
    return recreation_layout_prefix(layout, counts)


def reflow_nan_lian_access(layout, roads):
    road = recreation_road_anchor(roads, 'TD_103842')
    line = LineString([(x, z) for x, _, z in road['points']])
    half_width = max(12, road['width']) / 2
    asphalt = line.buffer(half_width, join_style='mitre')
    curb = line.buffer(half_width + .25, join_style='mitre')
    street = line.buffer(half_width + 3, join_style='mitre')
    index = next(i for i, row in enumerate(layout['gardens']) if row['site'] == NAN_LIAN_SITE_ID)
    garden = layout['gardens'][index]
    paths = union_all([Polygon(rings[0], rings[1:]) for rings in garden['paths']])
    other_access, old_access = [Polygon(rings[0], rings[1:]) for rings in garden['access']]
    parts = [part for part in geometry_polygons(old_access.difference(curb))
             if part.intersection(paths).area > .1 and part.intersection(street).area > .1]
    if (len(parts) != 1 or paths.intersection(asphalt).area > .01 or
            other_access.intersection(asphalt).area > .01):
        raise ValueError('Tai Hom Road does not leave the reviewed Nan Lian access')

    access = parts[0]
    retained = paths.union(other_access).union(access)
    removed = old_access.difference(retained)
    probe_area = retained.buffer(-1.1)
    samples = [sample for sample in garden['samples']
               if not old_access.covers(Point(sample)) or probe_area.covers(Point(sample))]
    probe = polylabel(access, tolerance=.05)
    if not probe_area.covers(probe):
        raise ValueError('Tai Hom Road leaves no safe Nan Lian entrance probe')
    samples.append(list(probe.coords[0]))

    min_x, min_z, max_x, max_z = removed.bounds
    paving, clipped, replacements = [], [], []
    for triangle in layout['paving']:
        xs, zs = zip(*triangle)
        if max(xs) < min_x or min(xs) > max_x or max(zs) < min_z or min(zs) > max_z:
            paving.append(triangle)
            continue
        polygon = Polygon(triangle)
        if polygon.intersection(removed).area <= 1e-8:
            paving.append(triangle)
            continue
        clipped.append(polygon)
        for part in geometry_polygons(polygon.difference(removed)):
            if part.area >= 1e-8:
                triangles = [[list(point) for point in triangle] for triangle in polygon_triangles(part)]
                paving.extend(triangles)
                replacements.extend(Polygon(triangle) for triangle in triangles)
    before = union_all(clipped)
    if (len(clipped) != 2 or len(replacements) != 5 or removed.difference(before).area > .001 or
            union_all(replacements).symmetric_difference(before.difference(removed)).area > .001):
        raise ValueError('Tai Hom Road changed paving beyond the reviewed Nan Lian access')

    rings = [[list(point) for point in ring.coords] for ring in [access.exterior, *access.interiors]]
    layout['gardens'][index] = {**garden, 'access': [garden['access'][0], rings],
                                'samples': samples, 'paving_area_m2': round(retained.area, 2)}
    layout['paving'] = paving
    return removed.area


def validate_followup_append(layout, retained):
    counts = {key: len(retained[key]) for key in STONECUTTERS_LAYOUT_COUNTS}
    if recreation_layout_prefix(layout, counts) | {'metadata': {}} != retained | {'metadata': {}}:
        raise AssertionError('Public open space append changed the retained recreation geometry')
    new_sites = layout['sites'][len(retained['sites']):]
    new_gardens = layout['gardens'][len(retained['gardens']):]
    new_fixtures = layout['fixtures'][len(retained['fixtures']):]
    new_paving = layout['paving'][len(retained['paving']):]
    retained_site_ids = {site['id'] for site in retained['sites']}
    expected_sites = [uid for uid in RETAINED_LAYOUT_ADDITIONS if uid not in retained_site_ids]
    if ([site['id'] for site in new_sites] != expected_sites or
            [garden['site'] for garden in new_gardens] != expected_sites or
            Counter(fixture['site'] for fixture in new_fixtures) !=
            Counter({site['id']: site['fixtures'] for site in new_sites})):
        raise AssertionError('Unexpected site or fixture records in the recreation append')
    survey = {garden['site']: union_all([Polygon(rings[0], rings[1:]) for rings in garden['rings']])
              for garden in new_gardens}
    if any(not survey[row['site']].covers(Point(row['position']).buffer(row['radius'])) for row in new_fixtures):
        raise AssertionError('Appended fixture leaves its surveyed site')
    new_paths = union_all([Polygon(rings[0], rings[1:]) for garden in new_gardens
                           for field in ('paths', 'access') for rings in garden[field]])
    if union_all([Polygon(triangle) for triangle in new_paving]).symmetric_difference(new_paths).area > .02:
        raise AssertionError('Appended paving does not match the new sites')
    old_space = union_all([Polygon(rings[0], rings[1:]) for garden in retained['gardens']
                           for field in ('rings', 'paths', 'access') for rings in garden[field]] +
                          [Polygon(sport['rings'][0], sport['rings'][1:]) for sport in retained['surfaces']])
    new_space = union_all([new_paths, *survey.values()])
    if new_space.intersects(old_space) or any(
            new_space.distance(Point(fixture['position'])) <= fixture['radius'] for fixture in retained['fixtures']):
        raise AssertionError('New public open space overlaps retained recreation clearance')


def matches_reviewed_stonecutters_survey(source):
    supplements = (KOWLOON_CITY_SOURCE, WONG_TAI_SIN_SOURCE,
                   WONG_TAI_SIN_DISTRICT_SOURCE, SHAM_SHUI_PO_SOURCE)
    surveys = []
    for payload in [source, *(path.read_bytes() for path in supplements)]:
        survey = json.loads(payload)
        metadata = survey.get('metadata', {})
        # Archive checksums, survey revisions, and geometries stay in the fingerprint.
        metadata.pop('retrieved_utc', None)
        metadata.pop('tile_manifest_sha256', None)
        for field in ('tiles', 'index_sources', 'source_manifests', 'requests'):
            rows = metadata.get(field)
            if isinstance(rows, list):
                for row in rows:
                    if isinstance(row, dict):
                        row.pop('retrieved_utc', None)
        surveys.append(survey)
    payload = json.dumps(surveys, separators=(',', ':'), sort_keys=True, allow_nan=False).encode('utf-8')
    return hashlib.sha256(payload).hexdigest() == STONECUTTERS_RECREATION_SURVEY_SHA256


def recreation_clearance_sha256(clearance):
    return hashlib.sha256(encoded(dict(sorted(clearance.items())))).hexdigest()


def require_reviewed_kwun_tong_inputs(clearance):
    road_digest = clearance['Data/cross-harbour.json']
    if road_digest in {KWUN_TONG_ROAD_CLEARANCE_SHA256, KWUN_TONG_TOWN_ROAD_CLEARANCE_SHA256} and (
            not KWUN_TONG_SITES or 'Data/kwun-tong-layout.json' not in clearance):
        raise ValueError('Reviewed Kwun Tong corridor requires its building layout and recreation survey')
    if road_digest == KWUN_TONG_TOWN_ROAD_CLEARANCE_SHA256 and 'Data/kwun-tong-town-layout.json' not in clearance:
        raise ValueError('Reviewed Kwun Tong town centre requires its building layout')


def matches_reviewed_stonecutters_clearance(clearance):
    return recreation_clearance_sha256(clearance) in {
        STONECUTTERS_RECREATION_CLEARANCE_SHA256, WONG_TAI_SIN_FOLLOWUP_CLEARANCE_SHA256,
        TAI_HOM_RECREATION_CLEARANCE_SHA256, KWUN_TONG_RECREATION_CLEARANCE_SHA256,
        KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256}


def supplemental_site_geometry_sha256(path):
    survey = json.loads(path.read_bytes())
    sites = {str(feature['properties']['SITEID']): feature['geometry'] for feature in survey['features']
             if feature['properties']['layer'] == 'Site'}
    payload = json.dumps(sites, separators=(',', ':'), sort_keys=True, allow_nan=False).encode('utf-8')
    return hashlib.sha256(payload).hexdigest()


def require_reviewed_kwun_tong_baseline(layout):
    if supplemental_site_geometry_sha256(WONG_TAI_SIN_FOLLOWUP_SOURCE) != WONG_TAI_SIN_FOLLOWUP_SITE_GEOMETRY_SHA256:
        raise ValueError('Reviewed Kwun Tong recreation requires the retained Wong Tai Sin follow-up geometry')
    baseline = recreation_layout_prefix(layout, BEFORE_KWUN_TONG_LAYOUT_COUNTS)
    if recreation_body_sha256(baseline) != BEFORE_KWUN_TONG_RECREATION_BODY_SHA256:
        raise ValueError('Saved recreation before Kwun Tong is damaged; restore the reviewed layout')
    return baseline


def validate_reviewed_stonecutters_content(source, data, actual_clearance):
    metadata = data['metadata']
    if KOWLOON_INFILL_BUILDING_INPUT in (actual_clearance or {}):
        network = kowloon_infill_network()
        predecessor = reviewed_recreation_clearance_digest(actual_clearance, network=network)
        if predecessor == KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256 and matches_reviewed_stonecutters_survey(source):
            retained = require_infill_recreation_baseline(data)
            if original_town_recreation_survey():
                if recreation_body_sha256(data) != KWUN_TONG_TOWN_RECREATION_BODY_SHA256:
                    raise AssertionError('Kowloon infill changed the reviewed town-centre recreation body')
            else:
                validate_followup_append(data, retained)
            provenance = reviewed_source_provenance(source)
            if (metadata.get(STONECUTTERS_BASELINE_CLEARANCE_KEY) != STONECUTTERS_BASELINE_CLEARANCE_SHA256 or
                    any(metadata.get(key) != value for key, value in provenance.items())):
                raise AssertionError('Kowloon infill recreation has stale survey provenance')
        validate_kowloon_infill_clearance(data, network)
        return
    reviewed = (actual_clearance is not None and matches_reviewed_stonecutters_clearance(actual_clearance)
                and matches_reviewed_stonecutters_survey(source))
    if reviewed or STONECUTTERS_BASELINE_CLEARANCE_KEY in metadata:
        digest = recreation_clearance_sha256(actual_clearance or {})
        if digest in {KWUN_TONG_RECREATION_CLEARANCE_SHA256, KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256}:
            retained = require_reviewed_kwun_tong_baseline(data)
            if (digest == KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256 and
                    supplemental_site_geometry_sha256(KWUN_TONG_SOURCE) == KWUN_TONG_SITE_GEOMETRY_SHA256):
                if recreation_body_sha256(data) != KWUN_TONG_TOWN_RECREATION_BODY_SHA256:
                    raise AssertionError('Kwun Tong town centre changed the reviewed recreation geometry')
                return
        else:
            tai_hom = digest == TAI_HOM_RECREATION_CLEARANCE_SHA256
            retained = reviewed_stonecutters_base(data, tai_hom=tai_hom)
            if not matches_reviewed_stonecutters_layout(retained, tai_hom=tai_hom):
                raise AssertionError('Preserved Stonecutters recreation content changed; restore the reviewed layout')
        validate_followup_append(data, retained)


def reviewed_stonecutters_provenance(source):
    if not matches_reviewed_stonecutters_survey(source):
        return None
    inputs, clearance = {}, {}
    for name in recreation_input_names():
        payload = (ROOT / name).read_bytes()
        inputs[name] = hashlib.sha256(payload).hexdigest()
        clearance[name] = clearance_input_sha256(name, payload)
    require_reviewed_kwun_tong_inputs(clearance)
    if not matches_reviewed_stonecutters_clearance(clearance):
        return None
    return {**reviewed_source_provenance(source), 'inputs_sha256': inputs,
            'clearance_inputs_sha256': clearance,
            STONECUTTERS_BASELINE_CLEARANCE_KEY: STONECUTTERS_BASELINE_CLEARANCE_SHA256}


def reviewed_source_provenance(source):
    metadata = combined_source(source)['metadata']
    return {'source_sha256': hashlib.sha256(source).hexdigest(),
            'retrieved_utc': metadata['retrieved_utc'], 'index_sources': metadata['index_sources'],
            'source_revisions': metadata['site_revisions'], 'sports_revisions': metadata['sports_revisions'],
            'tile_manifest_sha256': metadata['tile_manifest_sha256'], 'source_tiles': metadata['tiles'],
            'source_manifests': metadata['source_manifests']}


def preserve_stonecutters_waterfront_layout(source, previous):
    road_path = 'Data/cross-harbour.json'
    metadata = previous.get('metadata', {})
    if metadata.get('source_sha256') != hashlib.sha256(source).hexdigest():
        return None
    payload = (ROOT / road_path).read_bytes()
    network = json.loads(payload)
    waterfront = network.get('metadata', {}).get('sham_shui_po_waterfront')
    if not isinstance(waterfront, dict) or not matches_reviewed_stonecutters_layout(previous):
        return None

    roads = network['roads']
    triangles = network['ground_triangles']
    road_count = waterfront.get('previous_road_count')
    ground_count = waterfront.get('baseline_ground_triangle_count')
    if type(road_count) is not int or type(ground_count) is not int or \
            not (0 < road_count < len(roads) and 0 < ground_count < len(triangles)):
        return None
    previous_triangles = triangles[:ground_count]
    if hashlib.sha256(encoded(previous_triangles)).hexdigest() != waterfront.get('baseline_ground_triangles_sha256'):
        return None
    baseline = {'bounds': network['bounds'], 'ground_triangles': previous_triangles, 'roads': roads[:road_count]}
    baseline_digest = clearance_input_sha256(road_path, encoded(baseline))
    clearance_inputs = metadata.get('clearance_inputs_sha256', {})
    if baseline_digest != metadata.get(STONECUTTERS_BASELINE_CLEARANCE_KEY, clearance_inputs.get(road_path)):
        return None
    inputs = metadata.get('inputs_sha256')
    if inputs is None or any(hashlib.sha256((ROOT / name).read_bytes()).hexdigest() != digest
                             for name, digest in inputs.items() if name != road_path):
        return None
    if combined_source(source)['metadata']['source_manifests'] != metadata.get('source_manifests'):
        return None

    # The original entrance targets remain in the verified road prefix. Check
    # the same rectangular neighborhood used for the runtime access probes.
    park_scopes = []
    for garden in previous['gardens']:
        area = union_all([Polygon(rings[0], rings[1:]) for field in ('rings', 'paths', 'access')
                          for rings in garden[field]])
        xmin, zmin, xmax, zmax = area.bounds
        park_scopes.append(box(xmin - 20, zmin - 20, xmax + 20, zmax + 20))
    retained = union_all(park_scopes + [
        Polygon(surface['rings'][0], surface['rings'][1:]) for surface in previous['surfaces']
    ])
    added_ground = union_all([Polygon(triangle) for triangle in triangles[ground_count:]])
    added_roads = union_all([
        LineString([(point[0], point[2]) for point in road['points']])
        .buffer(max(12, road['width']) / 2 + 8, join_style='mitre')
        for road in roads[road_count:]
    ])
    added_clearance = union_all([added_ground, added_roads])
    if added_clearance.intersects(retained) or any(
            added_clearance.distance(Point(fixture['position'])) <= fixture['radius']
            for fixture in previous['fixtures']) or any(
                added_clearance.intersects(Polygon(triangle)) for triangle in previous['paving']):
        return None

    inputs[road_path] = hashlib.sha256(payload).hexdigest()
    clearance_inputs[road_path] = clearance_input_sha256(road_path, payload)
    metadata[STONECUTTERS_BASELINE_CLEARANCE_KEY] = baseline_digest
    return encoded(previous)


def kowloon_infill_network():
    from import_kowloon_infill import EDITION_KEY

    network = json.loads((ROOT / 'Data/cross-harbour.json').read_bytes())
    if EDITION_KEY not in network['metadata']:
        return None
    if not (ROOT / KOWLOON_INFILL_BUILDING_INPUT).is_file():
        raise FileNotFoundError('Compile the Kowloon infill building layout before refreshing recreation')
    return network


def reviewed_recreation_clearance_digest(clearance, *, network=None):
    if KOWLOON_INFILL_BUILDING_INPUT not in clearance:
        return recreation_clearance_sha256(clearance)

    from import_kowloon_infill import infill_baseline

    if network is None:
        network = kowloon_infill_network()
    if network is None:
        raise ValueError('Kowloon infill building clearance requires the reviewed infill road network')
    raw_roads = json.loads((ROOT / 'Data/cross-harbour-source.geojson').read_bytes())
    _, predecessor = infill_baseline(raw_roads, network)
    earlier = {name: digest for name, digest in clearance.items() if name != KOWLOON_INFILL_BUILDING_INPUT}
    road_path = 'Data/cross-harbour.json'
    earlier[road_path] = clearance_input_sha256(road_path, encoded(predecessor))
    require_reviewed_kwun_tong_inputs(earlier)
    return recreation_clearance_sha256(earlier)


def original_town_recreation_survey():
    return (supplemental_site_geometry_sha256(WONG_TAI_SIN_FOLLOWUP_SOURCE) == WONG_TAI_SIN_FOLLOWUP_SITE_GEOMETRY_SHA256 and
            supplemental_site_geometry_sha256(KWUN_TONG_SOURCE) == KWUN_TONG_SITE_GEOMETRY_SHA256)


def require_infill_recreation_baseline(previous):
    if not previous:
        raise ValueError('Kowloon infill requires a saved reviewed recreation layout')
    if supplemental_site_geometry_sha256(WONG_TAI_SIN_FOLLOWUP_SOURCE) == WONG_TAI_SIN_FOLLOWUP_SITE_GEOMETRY_SHA256:
        return require_reviewed_kwun_tong_baseline(previous)
    baseline = reviewed_stonecutters_base(previous, tai_hom=True)
    if not matches_reviewed_stonecutters_layout(baseline, tai_hom=True):
        raise ValueError('Saved recreation before the Wong Tai Sin follow-up is damaged; restore the reviewed layout')
    return baseline


def validate_kowloon_infill_clearance(layout, network):
    from import_kowloon_infill import BASE_ROAD_COUNT, BASE_SURFACE_COUNT

    buildings = json.loads((ROOT / KOWLOON_INFILL_BUILDING_INPUT).read_bytes())
    new_roads = [(LineString([(x, z) for x, _, z in road['points']]), max(12, road['width']) / 2)
                 for road in network['roads'][BASE_ROAD_COUNT:] if not road['tunnel'] or road.get('ramp', False)]
    new_asphalt = union_all([Polygon(triangle) for triangle in network['surface_triangles'][BASE_SURFACE_COUNT:]] +
                            [line.buffer(width, join_style='mitre') for line, width in new_roads])
    new_lots = union_all([Polygon(part['rings'][0], part['rings'][1:]) for part in buildings['buildings']] +
                         [Polygon(patch['polygon']) for patch in buildings['pavement_patches']])
    cover = geometry_polygons(union_all([new_asphalt, new_lots]))
    cover_index = STRtree(cover)

    def enters_cover(polygon):
        return sum(polygon.intersection(cover[index]).area
                   for index in cover_index.query(polygon, predicate='intersects')) > .01

    for row in layout['surfaces']:
        surface = Polygon(row['rings'][0], row['rings'][1:])
        if enters_cover(surface):
            raise ValueError('Kowloon infill enters a reviewed recreation surface: ' + row['source_id'])
    prop_cover = new_lots.union(union_all([line.buffer(width + 8, join_style='mitre') for line, width in new_roads]))
    props_index = STRtree(geometry_polygons(prop_cover))
    for fixture in layout['fixtures']:
        if len(props_index.query(Point(fixture['position']), predicate='dwithin', distance=fixture['radius'] - .01)):
            raise ValueError('Kowloon infill enters a reviewed recreation fixture: ' + fixture['site'])
    for triangle in layout['paving']:
        if enters_cover(Polygon(triangle)):
            raise ValueError('Kowloon infill enters reviewed recreation paving')


def retain_kowloon_infill_layout(source, previous):
    """Keep reviewed authored content during an infill or survey provenance refresh."""
    network = kowloon_infill_network()
    if network is None or not matches_reviewed_stonecutters_survey(source):
        return None
    inputs = {name: hashlib.sha256((ROOT / name).read_bytes()).hexdigest()
              for name in recreation_input_names()}
    clearance = clearance_inputs_sha256(inputs)
    if reviewed_recreation_clearance_digest(clearance, network=network) != KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256:
        return None
    baseline = require_infill_recreation_baseline(previous)
    original = original_town_recreation_survey()
    if not original or recreation_body_sha256(previous) != KWUN_TONG_TOWN_RECREATION_BODY_SHA256:
        return build(source, retained=baseline, kwun_tong_predecessor=original)
    metadata = {**previous['metadata'], **reviewed_source_provenance(source), 'inputs_sha256': inputs,
                'clearance_inputs_sha256': clearance,
                STONECUTTERS_BASELINE_CLEARANCE_KEY: STONECUTTERS_BASELINE_CLEARANCE_SHA256}
    return encoded({**previous, 'metadata': metadata})


def refresh(cache=None, manifest=None, source_path=SOURCE, target_path=TARGET):
    source = extract(cache, manifest) if cache is not None else source_path.read_bytes()
    validate_source_fragments(source)
    previous = target_path.read_bytes() if target_path.is_file() else None
    previous_data = json.loads(previous) if previous is not None else None
    layout = retain_kowloon_infill_layout(source, previous_data)
    provenance = reviewed_stonecutters_provenance(source) if layout is None else None
    if provenance is not None:
        if previous_data is None:
            raise ValueError('Saved Stonecutters recreation is missing or damaged; restore the reviewed layout')
        digest = recreation_clearance_sha256(provenance['clearance_inputs_sha256'])
        if digest in {KWUN_TONG_RECREATION_CLEARANCE_SHA256, KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256}:
            baseline = require_reviewed_kwun_tong_baseline(previous_data)
            original_town_site = (digest == KWUN_TONG_TOWN_RECREATION_CLEARANCE_SHA256 and
                                  supplemental_site_geometry_sha256(KWUN_TONG_SOURCE) == KWUN_TONG_SITE_GEOMETRY_SHA256)
            if original_town_site and recreation_body_sha256(previous_data) == KWUN_TONG_TOWN_RECREATION_BODY_SHA256:
                layout = encoded({**previous_data, 'metadata': {**previous_data.get('metadata', {}), **provenance}})
            else:
                # Recreate the published site in its original authoring context.
                # The issued layout still records and validates the full town inputs.
                layout = build(source, retained=baseline, kwun_tong_predecessor=original_town_site)
        else:
            tai_hom = digest == TAI_HOM_RECREATION_CLEARANCE_SHA256
            baseline = reviewed_stonecutters_base(previous_data, tai_hom=tai_hom)
            if tai_hom and not matches_reviewed_stonecutters_layout(baseline, tai_hom=True):
                original = reviewed_stonecutters_base(previous_data)
                if matches_reviewed_stonecutters_layout(original):
                    road_network = json.loads((ROOT / 'Data/cross-harbour.json').read_bytes())
                    reflow_nan_lian_access(original, road_network['roads'])
                    baseline = original
            if not matches_reviewed_stonecutters_layout(baseline, tai_hom=tai_hom):
                raise ValueError('Saved Stonecutters recreation is damaged; restore the reviewed layout')
            layout = build(source, retained=baseline)
    elif layout is None and previous_data is not None:
        layout = preserve_stonecutters_waterfront_layout(source, previous_data)
    if layout is None:
        layout = build(source)
        if previous_data is not None:
            current_data=json.loads(layout)
            current_metadata=current_data['metadata']
            previous_metadata=previous_data.get('metadata',{})
            clearance = current_metadata.get('clearance_inputs_sha256')
            same_clearance = (previous_metadata.get('inputs_sha256') == current_metadata['inputs_sha256'] or
                              clearance is not None and previous_metadata.get('clearance_inputs_sha256') == clearance)
            same_source = previous_metadata.get('source_sha256') == current_metadata['source_sha256']
            same_manifests = previous_metadata.get('source_manifests') == current_metadata['source_manifests']
            damaged_waterfront = (STONECUTTERS_BASELINE_CLEARANCE_KEY in previous_metadata and not any(
                matches_reviewed_stonecutters_layout(reviewed_stonecutters_base(previous_data, tai_hom=tai_hom),
                                                    tai_hom=tai_hom)
                for tai_hom in (False, True)))
            if damaged_waterfront:
                # Replacing paving may restore the complete independently pinned release.
                repaired = preserve_stonecutters_waterfront_layout(
                    source, {**previous_data, 'paving': current_data['paving']})
                if repaired is not None:
                    layout = repaired
                elif same_source and same_manifests and same_clearance:
                    raise ValueError('Saved Stonecutters recreation is damaged; restore the reviewed layout')
            elif (same_source and same_clearance and
                    (same_manifests or
                     sham_shui_po_append_preserves_fixture_clearance(current_data,previous_data))):
                layout=preserve_unchanged_park_layouts(layout,previous)
    actual_clearance = validate_layout(source, layout)
    data = json.loads(layout)
    validate_reviewed_stonecutters_content(source, data, actual_clearance)
    outputs = ([(source_path, source)] if cache is not None else []) + [(target_path, layout)]
    replace_outputs(outputs)
    print('ANTILA_EAST_OPEN_SPACE_IMPORT_OK:', len(data['surfaces']), 'source surfaces;',
          len(data['sports']), 'intact sport fittings;', len(data['fixtures']), 'fixtures;',
          len(data['paving']), 'paving triangles')


if __name__ == '__main__':
    if '--extract' in sys.argv:
        refresh(Path(sys.argv[sys.argv.index('--extract') + 1]), Path(sys.argv[sys.argv.index('--extract') + 2]))
    else:
        refresh()
