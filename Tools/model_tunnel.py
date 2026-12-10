"""Export road structures through Blender MCP from government XY geometry in metres.

Set ANTILA_CHING_CHEUNG_ONLY=True to export the Ching Cheung corridor and its crossings.
"""
import bpy
from base64 import urlsafe_b64encode
from collections import Counter
import hashlib
import importlib.util
import json
import math
from os import environ
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from mathutils import Vector
from mathutils.geometry import tessellate_polygon

project_override = globals().get('ANTILA_ROOT') or environ.get('ANTILA_ROOT')
if not project_override and not globals().get('__file__'):
    raise RuntimeError('Set ANTILA_ROOT to the checkout when running through Blender MCP.')
ROOT = Path(project_override or Path(__file__).resolve().parents[1]).expanduser().resolve()
ching_cheung_only = globals().get('ANTILA_CHING_CHEUNG_ONLY', False)
SINGLE_LANE_APPROACHES = {'TD_103438','TD_103954'}


def load_harbour_publication_lock():
    filename = 'export_runtime_harbour.py'
    # Blender MCP may provide the compiled filename without setting __file__.
    sibling = Path(sys._getframe().f_code.co_filename).resolve().with_name(filename)
    if not sibling.is_file():
        sibling = ROOT / 'Tools' / filename
    spec = importlib.util.spec_from_file_location('export_runtime_harbour', sibling)
    runtime_export = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(runtime_export)
    return runtime_export.harbour_publication_lock


def read_harbour_model_inputs(data_dir):
    harbour = (data_dir / 'cross-harbour.json').read_bytes()
    area = data_dir / 'kowloon-area-roads.json'
    terrain = data_dir / 'kowloon-area-terrain.json'
    return harbour, area.read_bytes() if area.is_file() else None, terrain.read_bytes() if terrain.is_file() else None


def harbour_input_digests(inputs):
    return tuple(hashlib.sha256(payload).hexdigest() if payload is not None else None for payload in inputs)


def publish_corridor_model(staged, target, data_dir, input_digests):
    with harbour_publication_lock(data_dir):
        if harbour_input_digests(read_harbour_model_inputs(data_dir)) != input_digests:
            raise RuntimeError('Harbour road data changed during deck export. Rebuild the deck model from the current roads.')
        staged.replace(target)


data_dir = ROOT / 'Data'
harbour_publication_lock = load_harbour_publication_lock()
with harbour_publication_lock(data_dir):
    harbour_payload, area_roads_payload, area_terrain_payload = read_harbour_model_inputs(data_dir)
road_input_digests = harbour_input_digests((harbour_payload, area_roads_payload, area_terrain_payload))
harbour_sha256 = road_input_digests[0]
data = json.loads(harbour_payload)
del harbour_payload

RELIEF_SOURCES = {
    'wong-tai-sin-relief-footprint.geojson': 'reviewed_footprint_sha256',
    'wong-tai-sin-relief-survey.json.gz': 'survey_archive_sha256',
    'wong-tai-sin-relief-survey.manifest.json': 'survey_manifest_sha256',
}
RELIEF_CLEARANCE_FIELDS = {
    'wong-tai-sin-district-boundary.geojson': [],
    'east-kowloon-buildings.geojson': [],
    'kowloon-north-buildings.geojson': [],
    'kowloon-tong-buildings-source.geojson': [],
    'east-kowloon-layout.json': ['buildings'],
    'kowloon-north-layout.json': ['buildings'],
    'east-kowloon-open-spaces.json': ['gardens', 'paving'],
}


def projected_area(a, b, c):
    return ((b[1]-a[1])*(c[0]-a[0])-(b[0]-a[0])*(c[1]-a[1]))/2


def relief_edges(triangles):
    return Counter(tuple(sorted(edge)) for a, b, c in triangles for edge in ((a, b), (b, c), (c, a)))


def validate_relief_geometry(relief, footprint, original):
    vertices = relief['vertices']
    if not vertices or any(len(point) != 3 or not all(math.isfinite(v) for v in point) or point[1] < 0
                           for point in vertices):
        raise ValueError('Invalid Wong Tai Sin relief vertices')
    positions = [(x, z) for x, _, z in vertices]
    if len(set(positions)) != len(positions):
        raise ValueError('Wong Tai Sin relief has overlapping projected vertices')
    areas = []
    layers = []
    for layer in ('raised_faces', 'planar_faces'):
        faces = relief[layer]
        if not faces or any(len(face) != 3 or any(type(i) is not int or not 0 <= i < len(vertices) for i in face)
                            for face in faces):
            raise ValueError(f'Invalid Wong Tai Sin relief {layer}')
        heights = [vertices[i][1] for face in faces for i in face]
        if (layer == 'raised_faces' and max(heights) == 0) or (layer == 'planar_faces' and any(heights)):
            raise ValueError(f'Wrong elevations in Wong Tai Sin relief {layer}')
        triangles = [tuple(positions[i] for i in face) for face in faces]
        triangle_areas = [projected_area(*triangle) for triangle in triangles]
        if any(area <= 0 for area in triangle_areas):
            raise ValueError(f'Degenerate or reversed Wong Tai Sin relief {layer}')
        areas.append(math.fsum(triangle_areas))
        layers.append(relief_edges(triangles))

    rings = footprint['geometry']['coordinates']
    ring_areas = [abs(math.fsum(a[0]*b[1]-b[0]*a[1] for a, b in zip(ring, ring[1:])))/2 for ring in rings]
    footprint_area = ring_areas[0] - math.fsum(ring_areas[1:])
    original_area = math.fsum(abs(projected_area(*triangle)) for triangle in original)
    if abs(areas[0]-footprint_area) > .001 or abs(math.fsum(areas)-original_area) > .001:
        raise ValueError('Wong Tai Sin relief does not cover the reviewed footprint and replaced ground')

    raised_edges, planar_edges = layers
    combined = raised_edges + planar_edges
    boundary = {edge for edge, count in combined.items() if count == 1}
    original_boundary = {edge for edge, count in relief_edges(original).items() if count == 1}
    seam = {edge for edge, count in raised_edges.items() if count == 1}
    raised_seam_vertices = {positions[i] for face in relief['raised_faces'] for i in face if vertices[i][1] == 0}
    if (max(combined.values()) > 2 or boundary != original_boundary or
            len(seam) != relief['metadata']['seam_edges'] or
            any(planar_edges[edge] != 1 or any(at not in raised_seam_vertices for at in edge)
                for edge in seam)):
        raise ValueError('Wong Tai Sin relief does not join the retained flat ground and hillside seam')


def load_ground_relief(data):
    relief_path = ROOT/'Data/wong-tai-sin-relief.json'
    if not relief_path.is_file():
        full_district = (any(key in data['metadata'] for key in ('wong_tai_sin_network_sections', 'wong_tai_sin_decks',
                                                               'sham_shui_po_waterfront', 'wong_tai_sin_connections')) or
                         any(route['name'] == 'Choi Hung → Hammer Hill' for route in data['routes']))
        if full_district:
            raise FileNotFoundError('Full Wong Tai Sin requires Data/wong-tai-sin-relief.json from Tools/import_wong_tai_sin_relief.py')
        return None, set()
    relief = json.loads(relief_path.read_bytes())
    metadata = relief['metadata']
    sources = {}
    for name, key in RELIEF_SOURCES.items():
        payload = (ROOT/'Data'/name).read_bytes()
        if hashlib.sha256(payload).hexdigest() != metadata.get(key):
            raise ValueError(f'Rebuild Wong Tai Sin relief with Tools/import_wong_tai_sin_relief.py for {name}')
        sources[name] = payload
    ground_triangles = data['ground_triangles']
    planar_payload = json.dumps(ground_triangles, separators=(',', ':')).encode()
    if hashlib.sha256(planar_payload).hexdigest() != metadata['ground_triangles_sha256']:
        raise ValueError('The Wong Tai Sin relief must be rebuilt against this harbour ground')
    surface_roads = [(road['width'], [(x, z) for x, _, z in road['points']])
                     for road in sorted(data['roads'], key=lambda road: road['id']) if not road['tunnel']]
    clearance_map = json.dumps([surface_roads, sorted(data['kowloon_boundary'])], ensure_ascii=False,
                               separators=(',', ':')).encode()
    files = metadata.get('clearance_files_sha256', {})
    if (files.keys() != RELIEF_CLEARANCE_FIELDS.keys() or
            hashlib.sha256(clearance_map).hexdigest() != metadata.get('clearance_map_sha256')):
        raise ValueError('Rebuild Wong Tai Sin relief with Tools/import_wong_tai_sin_relief.py for these roads and boundaries')
    for name, fields in RELIEF_CLEARANCE_FIELDS.items():
        recorded = files[name]
        payload = (ROOT/'Data'/name).read_bytes()
        if fields:
            source = json.loads(payload)
            payload = json.dumps([source[key] for key in fields], ensure_ascii=False,
                                 separators=(',', ':'), sort_keys=True).encode()
        if recorded['fields'] != fields or hashlib.sha256(payload).hexdigest() != recorded['sha256']:
            raise ValueError(f'Rebuild Wong Tai Sin relief with Tools/import_wong_tai_sin_relief.py for {name}')
    indices = relief['old_triangles']
    if not indices or any(type(i) is not int or not 0 <= i < len(ground_triangles) for i in indices):
        raise ValueError('Invalid planar ground replacement in the Wong Tai Sin relief')
    replaced = set(indices)
    if len(replaced) != len(indices):
        raise ValueError('Duplicate planar ground replacement in the Wong Tai Sin relief')
    original = [tuple(tuple(point) for point in ground_triangles[i]) for i in indices]
    validate_relief_geometry(relief, json.loads(sources['wong-tai-sin-relief-footprint.geojson']), original)
    return relief, replaced


def load_north_backdrop(data):
    path = ROOT/'Data/wong-tai-sin-north-backdrop.json'
    if 'wong_tai_sin_connections' not in data['metadata'] or not path.is_file():
        return ()
    backdrop = json.loads(path.read_bytes())
    metadata = backdrop['metadata']
    shoreline = json.loads((ROOT/'Data/east-kowloon-shoreline.geojson').read_bytes())
    mainland, = shoreline['kai_tak_coast_sources']['reclamation']['features']
    survey_bytes = json.dumps(mainland, separators=(',', ':'), ensure_ascii=False, sort_keys=True).encode()
    water_bytes = json.dumps(data['water_triangles'], separators=(',', ':')).encode()
    triangles = backdrop['triangles']
    if (metadata['mainland_feature_sha256'] != hashlib.sha256(survey_bytes).hexdigest() or
            metadata['water_triangles_sha256'] != hashlib.sha256(water_bytes).hexdigest() or
            not triangles):
        raise ValueError('Rebuild the Wong Tai Sin north backdrop with Tools/import_wong_tai_sin_backdrop.py')
    for triangle in triangles:
        if len(triangle) != 3 or any(len(point) != 2 for point in triangle):
            raise ValueError('Invalid Wong Tai Sin north backdrop triangle')
        area = projected_area(*triangle)
        if not math.isfinite(area) or area <= 0:
            raise ValueError('Invalid Wong Tai Sin north backdrop triangle')
    return triangles


def load_town_backdrop(data):
    water = data['water_triangles']
    edition = data['metadata'].get('kwun_tong_town_centre')
    if edition is None:
        return (), water
    path = ROOT/'Data/kwun-tong-town-backdrop.json'
    instruction = 'Rebuild the Kwun Tong town backdrop with Tools/import_kwun_tong_town_backdrop.py'
    if not path.is_file():
        raise FileNotFoundError(instruction)
    backdrop = json.loads(path.read_bytes())
    metadata = backdrop['metadata']
    for key in ('ground_triangles', 'water_triangles'):
        payload = json.dumps(data[key], separators=(',', ':'), allow_nan=False).encode()
        if hashlib.sha256(payload).hexdigest() != metadata.get(f'{key}_sha256'):
            raise ValueError(instruction)
    sea_archive = (ROOT/'Data/kwun-tong-town-ground-source.json.gz').read_bytes()
    if (metadata['mainland_feature_sha256'] != edition['terrain']['mainland_feature_sha256']
            or metadata['sea_fill_archive_sha256'] != hashlib.sha256(sea_archive).hexdigest()
            or metadata.get('southeast_seawall_objectid') != 189674):
        raise ValueError(instruction)

    geometry_fields = ('triangles', 'removed_water_indices', 'replacement_water_triangles')
    geometry = {key: backdrop[key] for key in geometry_fields}
    payload = json.dumps(geometry, separators=(',', ':'), allow_nan=False).encode()
    if hashlib.sha256(payload).hexdigest() != metadata.get('render_geometry_sha256'):
        raise ValueError(instruction)
    land, indices, replacements = (geometry[key] for key in geometry_fields)
    if (not indices or not land or any(type(i) is not int or not 0 <= i < len(water) for i in indices)
            or indices != sorted(set(indices))):
        raise ValueError('Invalid Kwun Tong backdrop water replacement')
    for triangle in land + replacements:
        if (len(triangle) != 3 or any(len(point) != 2 or not all(math.isfinite(v) for v in point) for point in triangle)
                or projected_area(*triangle) == 0):
            raise ValueError('Invalid Kwun Tong backdrop triangle')
    land_areas = [projected_area(*triangle) for triangle in land]
    cut_area = math.fsum(abs(projected_area(*water[i])) for i in indices)
    retained_area = math.fsum(abs(projected_area(*triangle)) for triangle in replacements)
    if min(land_areas) <= 0 or abs(cut_area - retained_area - math.fsum(land_areas)) > .01:
        raise ValueError('The Kwun Tong backdrop does not replace the reviewed water faces')
    removed = set(indices)
    return land, [triangle for i, triangle in enumerate(water) if i not in removed] + replacements


def load_kowloon_area_model(render_water):
    if area_roads_payload is None:
        return (), (), (), set(), (), None, render_water
    area = json.loads(area_roads_payload)
    metadata = area['metadata']
    data['area_road_junctions'] = metadata.get('road_junctions', ())
    data['shared_tunnel_walls'] = metadata.get('shared_tunnel_walls', ())
    data['ching_cheung_deck_ids'] = [*metadata.get('ching_cheung_deck_ids', ()),
                                    *metadata.get('so_uk_tai_po_deck_ids', ())]
    roads = area['roads'] + area.get('reprofiled_roads', [])
    ids = set(metadata.get('deck_ids', ()))
    decks = [road for road in roads if road['id'] in ids]
    underpass_ids = set(metadata.get('underpass_ids', ()))
    underpasses = [road for road in roads if road['id'] in underpass_ids]
    terrain_hash = metadata.get('terrain_sha256')
    if not terrain_hash:
        return (), decks, (), set(), (), None, render_water
    if area_terrain_payload is None:
        raise FileNotFoundError('Build Data/kowloon-area-terrain.json before exporting the harbour model')
    terrain = json.loads(area_terrain_payload)
    if (hashlib.sha256(area_terrain_payload).hexdigest() != terrain_hash or
            harbour_sha256 != terrain['metadata']['base_harbour_sha256'] or
            hashlib.sha256(json.dumps(render_water,separators=(',', ':')).encode()).hexdigest() != terrain['metadata']['render_water_sha256']):
        raise ValueError('Rebuild the area terrain and roads together before exporting the harbour model')
    removed = set(terrain['removed_render_water_indices'])
    if not removed or min(removed) < 0 or max(removed) >= len(render_water):
        raise ValueError('The Kowloon area terrain must replace reviewed water faces')
    render_water = [triangle for index, triangle in enumerate(render_water) if index not in removed]
    render_water += terrain['render_water_replacements']
    data['kowloon_boundary'] = terrain['boundary']
    ground_cut = set(terrain.get('removed_ground_indices', ()))
    ground_replacements = terrain.get('ground_replacements', ())
    ceiling = terrain.get('underpass_ceiling_y')
    if underpasses and (not ground_cut or not ground_replacements or ceiling is None or ceiling >= 0
                        or min(ground_cut) < 0 or max(ground_cut) >= len(data['ground_triangles'])):
        raise ValueError('The Kowloon underpass requires reviewed ground openings and a covered span')
    return terrain['ground_triangles'], decks, underpasses, ground_cut, ground_replacements, ceiling, render_water


# Check the compiled terrain before changing the Blender scene or any output.
relief, replaced = load_ground_relief(data)
north_backdrop = load_north_backdrop(data)
town_backdrop, render_water = load_town_backdrop(data)
area_ground, area_decks, area_underpasses, ground_cut, ground_replacements, underpass_ceiling, render_water = load_kowloon_area_model(render_water)
if ground_cut.intersection(replaced):
    raise ValueError('An underpass opening overlaps the surveyed hillside relief')
replaced = set(replaced) | ground_cut
area_underpass_ids = {road['id'] for road in area_underpasses}
ching_cheung_deck_ids = set(data.get('ching_cheung_deck_ids', ()))
if not ching_cheung_deck_ids <= {road['id'] for road in area_decks if road['elevated']}:
    raise ValueError('The Ching Cheung Road model requires reviewed elevated road sections')
if ching_cheung_only and not ching_cheung_deck_ids:
    raise ValueError('Build the Ching Cheung Road data before exporting its deck model')
previous = bpy.context.window.scene
if previous.name.startswith('Antila_CrossHarbour'):
    previous=bpy.data.scenes.get(previous.get('antila_previous_scene','')) or next(s for s in bpy.data.scenes if not s.name.startswith('Antila_CrossHarbour'))
    bpy.context.window.scene=previous


def remove_generated_objects(objects):
    meshes = {obj.data for obj in objects if obj.type == 'MESH'}
    for obj in objects:
        bpy.data.objects.remove(obj, do_unlink=True)
    materials = set()
    for mesh_data in meshes:
        if not mesh_data.users:
            materials.update(mat for mat in mesh_data.materials if mat and mat.name.startswith('CHT_'))
            bpy.data.meshes.remove(mesh_data)
    for material_data in materials:
        if not material_data.users:
            bpy.data.materials.remove(material_data)


try:
    for old in list(bpy.data.scenes):
        if old.name.startswith('Antila_CrossHarbour') and old != previous:
            remove_generated_objects(list(old.objects))
            bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new('Antila_CrossHarbour_ChingCheung' if ching_cheung_only else 'Antila_CrossHarbour')
    scene['antila_previous_scene']=previous.name
    bpy.context.window.scene = scene
    ching_cheung_objects = []


    def material(name, color, texture=None, emission=0):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bs = next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
        bs.inputs['Base Color'].default_value = (*color,1)
        bs.inputs['Roughness'].default_value = .8
        if texture:
            tex = m.node_tree.nodes.new('ShaderNodeTexImage')
            tex.image = bpy.data.images.load(str(ROOT/'Assets/Textures'/texture),check_existing=True)
            tex.image.pack()
            m.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
        if emission:
            bs.inputs['Emission Color'].default_value = (*color,1)
            bs.inputs['Emission Strength'].default_value = emission
        return m


    asphalt = material('CHT_asphalt',(.09,.10,.10),'asphalt.png')
    tiles = material('CHT_ceramic',(.65,.63,.54),'tunnel-tiles.png')
    concrete = material('CHT_concrete',(.19,.21,.20))
    exterior = material('CHT_exterior_stone',(.42,.45,.42),'pavement-stone.png')
    white = material('CHT_lane_white',(.82,.81,.67))
    lamp = material('CHT_lamp',(.85,.96,1),emission=3)
    amber = material('CHT_reflector',(.94,.57,.08),emission=.7)


    def mesh(name, vertices, faces, mat, uvs=None, *, ching_cheung=False):
        m = bpy.data.meshes.new(name)
        m.from_pydata([(p[0],-p[2],p[1]) for p in vertices],[],faces)
        m.materials.append(mat)
        uv = m.uv_layers.new()
        for f in m.polygons:
            for li in f.loop_indices:
                vi = m.loops[li].vertex_index
                p = vertices[vi]
                uv.data[li].uv = uvs[vi] if uvs else (p[0]/2,p[2]/2)
        obj = bpy.data.objects.new(name,m)
        scene.collection.objects.link(obj)
        if ching_cheung:
            ching_cheung_objects.append(obj)
        return obj


    def build_base_surfaces():
        # One triangulated surface with portal openings, used for both visible ground and physics.
        ground = [Vector((p[0],0,p[1])) for i,tri in enumerate(data['ground_triangles']) if i not in replaced for p in tri]
        ground.extend(Vector((x,0,z)) for triangle in ground_replacements for x,z in triangle)
        faces = []
        for i in range(0,len(ground),3):
            a,b,c = ground[i:i+3]
            faces.append((i,i+1,i+2) if (b-a).cross(c-a).y>0 else (i,i+2,i+1))
        first_relief_face=len(faces)
        if relief:
            offset=len(ground)
            ground.extend(Vector(point) for point in relief['vertices'])
            faces.extend(tuple(offset+i for i in face) for face in relief['raised_faces']+relief['planar_faces'])
        ground_obj=mesh('HarbourGround',ground,faces,concrete)
        if relief:
            for face in ground_obj.data.polygons[first_relief_face:]:
                face.use_smooth=True
        if area_ground:
            vertices = [Vector((x,0,z)) for triangle in area_ground for x,z in triangle]
            ground_faces = [(i,i+1,i+2) if (vertices[i+1]-vertices[i]).cross(vertices[i+2]-vertices[i]).y > 0
                            else (i,i+2,i+1) for i in range(0,len(vertices),3)]
            mesh('KowloonAreaGround',vertices,ground_faces,concrete)
        water = material('CHT_water',(.045,.16,.20))
        next(n for n in water.node_tree.nodes if n.type=='BSDF_PRINCIPLED').inputs['Roughness'].default_value = .3
        vertices = [Vector((p[0],-2,p[1])) for tri in render_water for p in tri]
        water_faces=[]
        for i in range(0,len(vertices),3):
            a,b,c=vertices[i:i+3]
            water_faces.append((i,i+1,i+2) if (b-a).cross(c-a).y>0 else (i,i+2,i+1))
        mesh('HarbourWater',vertices,water_faces,water)
        # These decorative meshes show dry land beyond the drivable boundary.
        for name, material_name, color, triangles in (
                ('WongTaiSinNorthBackdrop', 'CHT_north_backdrop', (.17,.22,.14), north_backdrop),
                ('KwunTongTownBackdrop', 'CHT_kwun_tong_backdrop', (.23,.24,.21), town_backdrop)):
            if triangles:
                backdrop = material(material_name,color)
                vertices = [Vector((x,-.15,z)) for triangle in triangles for x,z in triangle]
                faces = [(i,i+1,i+2) for i in range(0,len(vertices),3)]
                mesh(name,vertices,faces,backdrop)
        # Coast XY comes from LandsD iB1000; wall height and rectangular map cuts are authored.
        for tag,key in [('KowloonSeawall','kowloon_coastline'),('KowloonBoundary','kowloon_boundary'),('IslandSeawall','island_coastline'),('IslandBoundary','island_boundary')]:
            vs,fs=[],[]
            for line in data[key]:
                for a,b in zip(line,line[1:]):
                    a=Vector((a[0],0,a[1]));b=Vector((b[0],0,b[1]))
                    # Sub-millimetre source joins can collapse at GLB vertex precision.
                    if (b-a).length<.001:continue
                    side=(b-a).cross(Vector((0,1,0))).normalized()*.3
                    k=len(vs)
                    vs.extend(p+side*s+Vector((0,h,0)) for p in (a,b) for s,h in [(-1,-2.2),(1,-2.2),(1,1),(-1,1)])
                    # Outward faces make the wall top and both approaches collide from outside.
                    fs.extend(tuple(k+j for j in reversed(face)) for face in [(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)])
                    top=fs[-2]
                    assert (vs[top[1]]-vs[top[0]]).cross(vs[top[2]]-vs[top[0]]).y>0, 'Seawall top faces inward'
            mesh(tag,vs,fs,exterior)
        vertices = [Vector((p[0],.035,p[1])) for tri in data['surface_triangles'] for p in tri]
        faces=[]
        for i in range(0,len(vertices),3):
            a,b,c=vertices[i:i+3]
            faces.append((i,i+1,i+2) if (b-a).cross(c-a).y>0 else (i,i+2,i+1))
        mesh('RoadSurface',vertices,faces,asphalt)

    if not ching_cheung_only:
        build_base_surfaces()

    area_profiled_ids = area_underpass_ids | {road['id'] for road in area_decks}
    model_roads = [r for r in data['roads'] if not r['tunnel'] and r['id'] not in area_profiled_ids] + area_decks + area_underpasses
    for tube in data['tubes']:
        parts = [next(r for r in data['roads'] if r['id']==ident) for ident in tube['model_source_ids']]
        model_roads.append(dict(parts[0],points=[p for i,r in enumerate(parts) for p in r['points'][0 if i==0 else 1:]]))
    endpoints={}
    for road in model_roads:
        for p in (road['points'][0],road['points'][-1]):
            key=(round(p[0],1),round(p[2],1));endpoints[key]=endpoints.get(key,0)+1
    junctions=[Vector((x,0,z)) for (x,z),count in endpoints.items() if count>2]
    sections=[];raised_ends={}
    for road in model_roads:
        points = [Vector(p) for p in road['points']]
        area_underpass = road['id'] in area_underpass_ids
        if (road['tunnel'] and not area_underpass) or road.get('elevated',False):
            # Resample across source joins: a tiny final source segment can fold a wide road quad.
            import bisect
            arc=[0]
            for a,b in zip(points,points[1:]):arc.append(arc[-1]+(b-a).length)
            sampled=[]
            count=math.ceil(arc[-1]/4)
            for d in [i*arc[-1]/count if road.get('elevated',False) else min(i*4,arc[-1]) for i in range(count+1)]:
                j=min(len(points)-2,max(0,bisect.bisect_right(arc,d)-1))
                sampled.append(points[j].lerp(points[j+1],(d-arc[j])/(arc[j+1]-arc[j])))
            if road.get('elevated',False):sampled[0],sampled[-1]=points[0],points[-1]
            points=sampled
        rights = []
        for i,p in enumerate(points):
            direction = points[min(i+1,len(points)-1)]-points[max(0,i-1)]
            if road['id']=='TD_260969' and i and (p-points[i-1]).length<.25:
                # The portal cut and the next sample are 20 cm apart on the same straight.
                direction = p-points[i-1]
            rights.append(Vector((-direction.z,0,direction.x)).normalized())
        sections.append((road,points,rights))
        if road.get('elevated',False) or area_underpass:
            for i,sign in [(0,1),(-1,-1)]:
                if abs(points[i].y)>.01:raised_ends.setdefault(tuple(points[i]),[]).append((road,rights,i,sign))
    short_miter_roads = {'TD_260961', 'TD_260964', 'TD_260969'}
    points_by_id = {road['id']:points for road,points,_ in sections if road['id'] in short_miter_roads}
    for ends in raised_ends.values():
        if len(ends)!=2:continue
        (road_a,ra,ia,sa),(road_b,rb,ib,sb)=ends
        assert road_a['width']==road_b['width'], ('unequal raised join widths',road_a['id'],road_b['id'])
        a,b=ra[ia]*sa,rb[ib]*sb
        axis=(a-b).normalized()
        assert axis.dot(a)>.5, ('raised join turns too sharply',road_a['id'],road_b['id'])
        # One shared miter keeps both road edges and slab walls joined without moving the centreline.
        miter=axis/axis.dot(a)
        ra[ia],rb[ib]=miter*sa,-miter*sb
        for road,rights,end,_ in ends:
            points = points_by_id.get(road['id'])
            adjacent = 1 if end == 0 else -2
            if points is not None and (points[end]-points[adjacent]).length<2:
                # Carry the shared cross-section across a short terminal segment to avoid a folded inside edge.
                rights[adjacent] = rights[end]
    print('ANTILA_RAISED_JOINS:',sum(len(ends)==2 for ends in raised_ends.values()),'shared cross-sections')

    trimmed_start = {}
    deck_edge_origins = {}

    def build_deck_merge(merge, sections):
        ends = merge.get('ends')
        if ends is None:
            ends = dict.fromkeys(merge['approaches'], -1)
            ends[merge['departure']] = 0
        name = merge.get('name', 'HammerHillMerge')
        ching_cheung = bool(ching_cheung_deck_ids.intersection(ends))
        if ching_cheung and not ching_cheung_deck_ids.issuperset(ends):
            raise ValueError(f'{name} crosses the Ching Cheung Road model partition')
        if ching_cheung_only and not ching_cheung:
            return sections
        height = merge['height_m']
        by_id = {road['id']: (road, points, rights) for road, points, rights in sections}
        first = next(iter(ends))
        center = by_id[first][1][ends[first]]
        assert abs(center.y - height) < .0001, 'The shared junction must be level'
        trimmed = {}
        corners = []
        for ident,end in ends.items():
            road, points, rights = by_id[ident]
            incoming = end == -1
            assert end in (0,-1) and (road['elevated'] or road['tunnel']) and (points[end] - center).length < .001
            flat = [i for i, point in enumerate(points) if abs(point.y - height) < .0001]
            assert flat, f'{ident}: no sampled level merge section'
            if 'trim_m' in merge:
                toward_road = range(len(points)-2,-1,-1) if incoming else range(1,len(points))
                previous = end
                length = 0
                index = end
                for candidate in toward_road:
                    length += (points[candidate] - points[previous]).length
                    previous = candidate
                    if length >= merge['trim_m'][ident]:
                        index = candidate
                        break
                assert index in flat, (ident,'junction trim is outside its level apron')
            else:
                index = min(flat) if incoming else max(flat)
                assert flat == list(range(index, len(points)) if incoming else range(index + 1))
            kept = slice(0, index + 1) if incoming else slice(index, None)
            assert len(points[kept]) >= 2 and 0 < index < len(points) - 1
            if not incoming:
                trimmed_start[ident] = trimmed_start.get(ident,0) + index
                if road.get('deck_edge_profiles_m'):
                    # Explicit edge controls use the original stored chainage, before trimming the apron.
                    removed = sum((points[i+1]-points[i]).length for i in range(index))
                    deck_edge_origins[ident] = deck_edge_origins.get(ident, 0) + removed
            trimmed[ident] = points[kept], rights[kept]
            half = road['width'] / 2
            for offset in (-half, half):
                corners.append((ident, points[index] + rights[index] * offset))

        corners.sort(key=lambda item: math.atan2(item[1].z - center.z, item[1].x - center.x))
        vertices = [point for _, point in corners]
        sides = []
        seam_ids = set()
        count = len(vertices)
        for i, (ident, _) in enumerate(corners):
            j = (i + 1) % count
            if ident == corners[j][0]:
                seam_ids.add(ident)
            else:
                sides.append((i, j, j + count, i + count))
        assert seam_ids == set(trimmed), 'The merge apron must share all three deck cross-sections'
        faces = []
        for a, b, c in tessellate_polygon([vertices]):
            normal = (vertices[b] - vertices[a]).cross(vertices[c] - vertices[a]).y
            assert abs(normal) > .001, 'The merge apron has a degenerate triangle'
            faces.append((a, b, c) if normal > 0 else (a, c, b))
        assert len(faces) == count - 2, 'The merge apron must cover its full outline'
        floor = [point + Vector((0, .035, 0)) for point in vertices]
        mesh('Road_'+name, floor, faces, asphalt, ching_cheung=ching_cheung)
        if height < 0:
            covered = merge.get('covered', False)
            top_y = underpass_ceiling if covered else 0
            top = [Vector((point.x,top_y,point.z)) for point in vertices]
            mesh(('CoveredWall_' if covered else 'TrenchWall_')+name, top+floor,
                 [tuple(reversed(face)) for face in sides], tiles if covered else concrete)
            if covered:mesh('Ceiling_'+name,top,[tuple(reversed(face)) for face in faces],concrete)
        else:
            bottom = [point + Vector((0, -.65, 0)) for point in vertices]
            mesh('DeckSoffit_'+name, bottom, [tuple(reversed(face)) for face in faces], exterior,
                 ching_cheung=ching_cheung)
            mesh('DeckFascia_'+name, floor + bottom, sides, exterior, ching_cheung=ching_cheung)
            if ching_cheung:
                # Guard the outside edges while leaving the three connected carriageways open.
                rail_top = [point + Vector((0, .8, 0)) for point in vertices]
                mesh('DeckRail_'+name, floor + rail_top, sides, exterior, ching_cheung=True)
        print('ANTILA_HARBOUR_ROAD_JUNCTION:',name,len(faces),'apron triangles and',len(sides),'exterior faces')
        return [(road, *trimmed.get(road['id'], (points, rights))) for road, points, rights in sections]

    merge = data['metadata'].get('wong_tai_sin_decks', {}).get('merge')
    if merge:
        sections = build_deck_merge(merge,sections)
    tunnel_roofs = {road['id']:(points,rights) for road,points,rights in sections if road['id'] in area_underpass_ids}
    for merge in data.get('area_road_junctions', ()):
        sections = build_deck_merge(merge,sections)
    shared_tunnel_walls = () if ching_cheung_only else data.get('shared_tunnel_walls', ())
    wall_road_ids = {ident for group in shared_tunnel_walls for ident in group}
    wall_footprints = {}
    for road,points,rights in sections:
        ident = road['id']
        if ident not in wall_road_ids:continue
        start = trimmed_start.get(ident,0)
        half = road['width']/2
        footprints = []
        for index in road['covered_segments']:
            i=index-start
            if not 0<=i<len(points)-1:continue
            a,b=points[i],points[i+1]
            assert abs(a.y-b.y)<.001, 'Shared tunnel walls need a common flat floor'
            r,s=rights[i]*half,rights[i+1]*half
            polygon=[Vector((p.x,p.z)) for p in (a-r,a+r,b+s,b-s)]
            footprints.append((a.y,polygon))
        wall_footprints[ident]=footprints

    def cross_xz(a,b):
        return a.x*b.y-a.y*b.x

    def wall_spans(a,b,blockers):
        start=Vector((a.x,a.z))
        delta=Vector((b.x-a.x,b.z-a.z))
        spans=[(0,1)]
        for height,polygon in blockers:
            if abs(height-a.y+.035)>.01:continue
            # Clip the wall against this neighboring road's convex pavement strip.
            first=cross_xz(polygon[1]-polygon[0],polygon[2]-polygon[1])
            sign=1 if first>0 else -1
            lo,hi=0,1
            for p,q in zip(polygon,polygon[1:]+polygon[:1]):
                edge=q-p
                side=sign*cross_xz(edge,start-p)-.001*edge.length
                slope=sign*cross_xz(edge,delta)
                if abs(slope)<1e-7:
                    if side<0:lo,hi=1,0;break
                elif slope>0:
                    lo=max(lo,-side/slope)
                else:
                    hi=min(hi,-side/slope)
                if lo>=hi:break
            if lo>=hi:continue
            spans=[piece for a,b in spans for piece in ((a,min(b,lo)),(max(a,hi),b)) if piece[1]-piece[0]>.0001]
            if not spans:break
        return spans

    wall_blockers = {ident:[footprint for peer in group if peer!=ident for footprint in wall_footprints[peer]]
                     for group in shared_tunnel_walls for ident in group}
    for road,points,rights in sections:
        ching_cheung = road['id'] in ching_cheung_deck_ids
        if ching_cheung_only and not ching_cheung:
            continue
        half = road['width']/2
        distance = [0]
        for a,b in zip(points,points[1:]): distance.append(distance[-1]+(b-a).length)
        if road['id']=='TD_101955':
            # The K51 ramp runs alongside the retained TD_99993 bus lanes. Fit the
            # shared side of the pavement, rail and fascia to the available width.
            edges=((0,half),(12,half),(22,3.55),(40,3.55),(60,2.8),(64,2.65),(76,2.65),(98,half))
        elif road['id']=='TD_101782' and any(r['id']=='TD_101781' for r in area_decks):
            # Keep the inside edge clear of the new reciprocal K51 carriageway.
            edges=((0,half),(6,half),(11,3.5),(35,3.5),(41,half))
        else:
            edges=()
        def sample_edge(controls, origin=0):
            if not controls:
                return None
            return [next((a+(b-a)*(station-start)/(end-start)
                          for (start,a),(end,b) in zip(controls,controls[1:]) if station<=end),half)
                    for station in (d+origin for d in distance)]
        edge_profiles = road.get('deck_edge_profiles_m', {})
        edge_origin = deck_edge_origins.get(road['id'], 0)
        left_edges = sample_edge(edge_profiles['left'], edge_origin) if 'left' in edge_profiles else sample_edge(edges)
        right_edges = sample_edge(edge_profiles.get('right',()), edge_origin)

        def strip(name, offsets, mat, reverse=False, segments=None, section=None):
            strip_points, strip_rights = section or (points,rights)
            stations = distance
            if section is not None:
                stations = [0]
                for a,b in zip(strip_points,strip_points[1:]):stations.append(stations[-1]+(b-a).length)
            vs,fs,uvs = [],[],[]
            for i,(p,r) in enumerate(zip(strip_points,strip_rights)):
                if i==0 and name=='DeckRailRight' and road['id']=='TD_101954':
                    # Keep the start of the divider clear of the retained turn at the fork.
                    fraction=min(1/stations[1],1)
                    p=p.lerp(strip_points[1],fraction)
                    r=r.lerp(strip_rights[1],fraction)
                for x,y in offsets:
                    if y is None:y=(underpass_ceiling if name.startswith(('Ceiling','Covered')) else 0)-p.y
                    fit_left=left_edges is not None and x<=-half and (edges or left_edges[i]<half)
                    fit_right=right_edges is not None and x>=half and right_edges[i]<half
                    if fit_left:x+=half-left_edges[i]
                    if fit_right:x-=half-right_edges[i]
                    # Blend the slab into ground at ramp entries instead of a wheel-catching vertical edge.
                    if name in ('DeckLeft','DeckRight') and y==-.65 and p.y<.65:
                        shoulder=.04 if fit_left or fit_right else 1
                        x+=math.copysign(shoulder*(1-p.y/.65),x);y=-p.y
                    vs.append(p+r*x+Vector((0,y,0)))
                    uvs.append((stations[i]/2,(y if 'Wall' in name else x)/2))
            for i in range(len(strip_points)-1) if segments is None else segments:
                if name.startswith('DeckRail') and min(points[i].y,points[i+1].y) < 1.1:
                    continue
                face=(2*i,2*i+1,2*i+3,2*i+2)
                fs.append(tuple(reversed(face)) if reverse else face)
            blockers=wall_blockers.get(road['id']) if name.startswith('CoveredWall') else None
            if blockers:
                vertices,quads,texture=[],[],[]
                for a,b,c,d in fs:
                    low_a,low_b=(a,d) if vs[a].y<vs[b].y else (b,c)
                    for lo,hi in wall_spans(vs[low_a],vs[low_b],blockers):
                        # Neighboring pavement strips share seams. Discard millimetre slivers
                        # left between their inward clipping tolerances.
                        if (hi-lo)*(vs[low_b]-vs[low_a]).length<.005:continue
                        k=len(vertices)
                        for left,right,t in ((a,d,lo),(b,c,lo),(b,c,hi),(a,d,hi)):
                            vertices.append(vs[left].lerp(vs[right],t))
                            texture.append(tuple(x+(y-x)*t for x,y in zip(uvs[left],uvs[right])))
                        quads.append((k,k+1,k+2,k+3))
                vs,fs,uvs=vertices,quads,texture
            if name=='Road' and (road['tunnel'] or road.get('elevated',False)):
                for a,b,c,d in fs:
                    for i,j,k in [(a,b,c),(a,c,d)]:
                        normal=(vs[j]-vs[i]).cross(vs[k]-vs[i])
                        assert normal.y > normal.length*.97, (road['id'],'folded or steep floor triangle',i)
            if name in ('DeckLeft','DeckRight'):
                for i,(a,b,c,d) in enumerate(fs):
                    if max(points[i].y,points[i+1].y)<.3:
                        assert (vs[b]-vs[a]).cross(vs[c]-vs[a]).y>0, (road['id'],'inverted ramp shoulder')
            if fs:mesh(name+'_'+road['id'],vs,fs,mat,uvs,ching_cheung=ching_cheung)

        if road['tunnel'] or road.get('elevated',False):strip('Road',[(-half,.035),(half,.035)],asphalt)
        if road.get('elevated',False):
            strip('DeckSoffit',[(-half,-.65),(half,-.65)],exterior,True)
            strip('DeckLeft',[(-half,.035),(-half,-.65)],exterior,True)
            strip('DeckRight',[(half,-.65),(half,.035)],exterior,True)
        if road in area_decks:
            strip('DeckRailLeft',[(-half,.8),(-half,.035)],exterior,True)
            strip('DeckRailRight',[(half,.035),(half,.8)],exterior,True)
        if road['id'] in area_underpass_ids:
            start = trimmed_start.get(road['id'],0)
            covered = [i-start for i in road['covered_segments'] if start<=i<start+len(points)-1]
            open_cut = [i for i,(a,b) in enumerate(zip(points,points[1:]))
                        if i not in covered and min(a.y,b.y)<0]
            strip('TrenchWallLeft',[(-half,None),(-half,.035)],concrete,segments=open_cut)
            strip('TrenchWallRight',[(half,.035),(half,None)],concrete,segments=open_cut)
            strip('TrenchCopingLeft',[(-half-.38,None),(-half,None)],exterior,segments=open_cut)
            strip('TrenchCopingRight',[(half,None),(half+.38,None)],exterior,segments=open_cut)
            strip('CoveredWallLeft',[(-half,None),(-half,.035)],tiles,segments=covered)
            strip('CoveredWallRight',[(half,.035),(half,None)],tiles,segments=covered)
            strip('Ceiling',[(-half,None),(half,None)],concrete,True,segments=road['covered_segments'],
                  section=tunnel_roofs[road['id']])
            continue
        if road['tunnel']:
            other_tube_edges=[(Vector((a[0],a[2])),Vector((b[0],b[2])),r['width']/2)
                for r in model_roads if r['tunnel'] and r['id']!=road['id'] and r['id'] not in area_underpass_ids
                for a,b in zip(r['points'],r['points'][1:]) if a[0]!=b[0] or a[2]!=b[2]]
            strip('WallLeft',[(-half,5.6),(-half,.035)],tiles)
            strip('WallRight',[(half,.035),(half,5.6)],tiles)
            strip('Ceiling',[(-half,5.6),(half,5.6)],concrete,True)
            # Continuous raised service ledges leave a 7.3 m carriageway inside each tube.
            strip('KerbLeft',[(-half,.28),(-3.95,.28)],concrete)
            strip('KerbRight',[(3.95,.28),(half,.28)],concrete)
            # Exterior concrete stays outside the existing shell and bus clearance envelope.
            # The interior tiles and roof retain their original geometry and lighting layer.
            for tag in ['Walls','Roof']:
                vs,fs=[],[]
                for i in range(len(points)-1):
                    if max(points[i].y,points[i+1].y)<(-6.6 if tag=='Walls' else -5.5):continue
                    for side in ([-1,1] if tag=='Walls' else [1]):
                        section=[]
                        for p,r in zip(points[i:i+2],rights[i:i+2]):
                            lo=min(-.2,p.y) if tag=='Walls' else p.y+5.62
                            hi=max(.85,p.y+5.95) if tag=='Walls' else p.y+5.95
                            left,right=(4.62*side,5.35*side) if tag=='Walls' else (-4.62,4.62)
                            for x,y in [(left,lo),(right,lo),(right,hi),(left,hi)]:
                                section.append(Vector((p.x,0,p.z))+r*x+Vector((0,y,0)))
                        # A conservative circle excludes cladding from the adjacent tube at converging portals.
                        flat=[Vector((p.x,p.z)) for p in section];center=sum(flat,Vector((0,0)))/len(flat)
                        radius=max((p-center).length for p in flat)
                        if any((center-a.lerp(b,max(0,min(1,(center-a).dot(b-a)/(b-a).length_squared)))).length<width+radius+.15
                            for a,b,width in other_tube_edges):continue
                        k=len(vs);vs.extend(section)
                        fs.extend(tuple(k+j for j in face) for face in [(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)])
                mesh('Exterior'+tag+'_'+road['id'],vs,fs,exterior)
        # Repeating paint and fixtures are joined per source section, not individual nodes.
        for tag,mat in [('Paint',white),('Lamps',lamp),('Reflectors',amber)]:
            vs,fs = [],[]
            for i in range(len(points)-1):
                if tag=='Paint':
                    # Solid lane divider inside the tunnel, broken lines on approaches.
                    if not road['tunnel'] and i%3:continue
                    # The westbound Tai Po exit carries one bus lane beside the lower road.
                    if road['id']=='TD_106669' and left_edges and min(left_edges[i],left_edges[i+1])<2.64:continue
                    if not road['tunnel'] and any(((points[i]+points[i+1])/2-p).length<12 for p in junctions):continue
                    specs=[] if road['id'] in SINGLE_LANE_APPROACHES and road['width']<5 else [(-.065,.065,.055)]
                    if road['tunnel']:specs += [(-3.78,-3.66,.055),(3.66,3.78,.055)]
                    for left,right,y in specs:
                        a=points[i];b=points[i+1]
                        q=[a+rights[i]*left,a+rights[i]*right,b+rights[i+1]*right,b+rights[i+1]*left]
                        k=len(vs);vs.extend(p+Vector((0,y,0)) for p in q);fs.append((k,k+1,k+2,k+3))
                elif road['tunnel'] and i%(3 if tag=='Lamps' else 5)==0:
                    for side in [-1,1]:
                        p=points[i];r=rights[i];f=(points[i+1]-p).normalized()
                        y=4.8 if tag=='Lamps' else .7
                        length=1.2 if tag=='Lamps' else .13
                        height=.09 if tag=='Lamps' else .08
                        c=p+r*(half-.025)*side+Vector((0,y,0))
                        k=len(vs);vs.extend([c-f*length,c+f*length,c+f*length+Vector((0,height,0)),c-f*length+Vector((0,height,0))]);fs.append((k,k+1,k+2,k+3))
            if vs:mesh(tag+'_'+road['id'],vs,fs,mat,ching_cheung=ching_cheung)

    # Portal frames are authored in the scene using the same world-space endpoints.
    for tube in () if ching_cheung_only else data['tubes']:
      for end in [0,-1]:
        section = next(r for r in data['roads'] if r['id']==tube['model_source_ids'][end])
        p=Vector(section['points'][end]);f=(Vector(section['points'][1 if end==0 else -2])-p).normalized()
        yaw=math.atan2(f.x,-f.z)
        for side in [-1,1]:
            r=Vector((-f.z,0,f.x)).normalized()
            at=p+r*side*5.15+Vector((0,3.05,0))
            bpy.ops.mesh.primitive_cube_add(size=1,location=(at.x,-at.z,at.y))
            obj=bpy.context.object;obj.name='PortalPillar';obj.dimensions=(1.2,3.5,6.1);obj.rotation_euler.z=-yaw
            obj.data.materials.append(exterior)
        bpy.ops.mesh.primitive_cube_add(size=1,location=(p.x,-p.z,6.1))
        obj=bpy.context.object;obj.name='PortalLintel';obj.dimensions=(11.5,3.5,1);obj.rotation_euler.z=-yaw;obj.data.materials.append(exterior)

    def export_model(path, objects):
        selected = set(objects)
        for obj in scene.objects:
            obj.select_set(obj in selected)
        bpy.context.view_layer.objects.active = objects[0]
        result = bpy.ops.export_scene.gltf(filepath=str(path),export_format='GLB',
            use_selection=True,use_active_scene=True,export_yup=True,export_apply=True)
        if 'FINISHED' not in result:
            raise RuntimeError(f'Blender did not export {path.name}')

    models = ROOT/'Assets/Models'
    if ching_cheung_deck_ids:
        prefixes = ('Road_', 'DeckSoffit_', 'DeckLeft_', 'DeckRight_', 'DeckRailLeft_', 'DeckRailRight_', 'Paint_')
        expected = {prefix+ident for ident in ching_cheung_deck_ids for prefix in prefixes}
        corridor_junctions = sorted(
            (row for row in data.get('area_road_junctions', ()) if ching_cheung_deck_ids.intersection(row['ends'])),
            key=lambda row: row['name'])
        expected.update(prefix+row['name'] for row in corridor_junctions
                        for prefix in ('Road_', 'DeckSoffit_', 'DeckFascia_', 'DeckRail_'))
        if {obj.name for obj in ching_cheung_objects} != expected:
            raise ValueError('The Ching Cheung Road model is missing a roadway, deck, rail or marking mesh')
        profiles = sorted((road for road in area_decks if road['id'] in ching_cheung_deck_ids), key=lambda road: road['id'])
        payload = json.dumps(profiles+corridor_junctions, ensure_ascii=False, separators=(',', ':'), allow_nan=False).encode()
        profile_hash = urlsafe_b64encode(hashlib.sha256(payload).digest()).decode().rstrip('=')
        receipt = bpy.data.objects.new('ChingCheungProfile_'+profile_hash, None)
        scene.collection.objects.link(receipt)
        target = models/'ching-cheung-road.glb'
        try:
            with TemporaryDirectory(prefix='.ching-cheung-', dir=models) as directory:
                staged = Path(directory)/target.name
                export_model(staged, ching_cheung_objects+[receipt])
                publish_corridor_model(staged, target, data_dir, road_input_digests)
        finally:
            bpy.data.objects.remove(receipt, do_unlink=True)
        print('ANTILA_CHING_CHEUNG_MODEL_OK:',len(ching_cheung_deck_ids),'deck roads;',
              len(ching_cheung_objects),'isolated meshes')
    if not ching_cheung_only:
        remove_generated_objects(ching_cheung_objects)
        objects = list(scene.objects)
        export_model(models/'cross-harbour.glb', objects)
        bpy.data.libraries.write(str(ROOT/'Art/cross-harbour.blend'),{scene})
        print('ANTILA_TUNNEL_MODEL_OK:',len(objects),'isolated objects; government alignment, two tubes, ceramic walls and lamps')
finally:
    bpy.context.window.scene=previous
