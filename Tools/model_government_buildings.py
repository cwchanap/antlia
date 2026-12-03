"""Run through Blender MCP after import_buildings.py. One GLB with spatial mesh chunks."""
import bpy
import hashlib
import importlib.util
import json
import math
import sys
from os import environ
from pathlib import Path

project_override = globals().get('ANTILA_ROOT') or environ.get('ANTILA_ROOT')
if not project_override and not globals().get('__file__'):
    raise RuntimeError('Set ANTILA_ROOT to the checkout when running through Blender MCP.')
ROOT = Path(project_override or Path(__file__).resolve().parents[1]).expanduser().resolve()
ISLAND = globals().get('ISLAND',False)
NORTH = globals().get('NORTH',False)
WEST = globals().get('WEST',False)
NORTHWEST = globals().get('NORTHWEST',False)
KWAI_CHUNG = globals().get('KWAI_CHUNG',False)
TSUEN_WAN = globals().get('TSUEN_WAN',False)
WEST_COAST = globals().get('WEST_COAST',False)
EAST_KOWLOON = globals().get('EAST_KOWLOON',False)
KWUN_TONG = globals().get('KWUN_TONG',False)
KWUN_TONG_TOWN = globals().get('KWUN_TONG_TOWN',False)
KOWLOON_INFILL = globals().get('KOWLOON_INFILL',False)
KOWLOON_AREA = globals().get('KOWLOON_AREA',False)
if (KOWLOON_INFILL and KOWLOON_AREA) or (
        (KOWLOON_INFILL or KOWLOON_AREA) and any((ISLAND, NORTH, WEST, NORTHWEST, KWAI_CHUNG, TSUEN_WAN,
                                                WEST_COAST, EAST_KOWLOON, KWUN_TONG, KWUN_TONG_TOWN))):
    raise ValueError('Export the Kowloon infill and area building cohorts separately')
ASSET = 'kowloon-area-buildings' if KOWLOON_AREA else 'kowloon-infill-buildings' if KOWLOON_INFILL else 'kwun-tong-town-buildings' if KWUN_TONG_TOWN else 'kwun-tong-buildings' if KWUN_TONG else 'hung-hom-buildings' if EAST_KOWLOON else 'west-coast-buildings' if WEST_COAST else 'tsuen-wan-buildings' if TSUEN_WAN else 'kwai-chung-buildings' if KWAI_CHUNG else 'lai-chi-kok-buildings' if NORTHWEST else 'west-kowloon-buildings' if WEST else 'kowloon-north-buildings' if NORTH else 'island-buildings' if ISLAND else 'kowloon-buildings'
EAST_ASSETS = ('hung-hom-buildings', 'to-kwa-wan-buildings', 'kowloon-city-buildings',
               'wong-tai-sin-buildings', 'kai-tak-buildings', 'diamond-hill-buildings')
PLAZA_HOLLYWOOD_ID = 323260
DIAMOND_HILL_PTI_ROADS = {'TD_165034', 'TD_104067', 'TD_104128'}
KWUN_TONG_STATION_ID = 293134
KWUN_TONG_STATION_GEOMETRY_FIELDS = ('center', 'rings', 'roof', 'height', 'base_height', 'underpass_supports')
KWUN_TONG_STATION_GEOMETRY_SHA256 = 'a08fe9ad22361f77ddafe65b2a45e63de6b6da7561b8c018c97a93bd674fa6ac'


def east_building_asset(x, northing):
    # Chunk origins use the 128 m grid. Diamond Hill takes only cells outside
    # the established Wong Tai Sin and Kai Tak building extents.
    if northing >= 4864:
        return 'diamond-hill-buildings' if x >= 3200 or northing >= 6528 else 'wong-tai-sin-buildings'
    if x >= 3328:
        return 'diamond-hill-buildings' if northing >= 3840 else 'kai-tak-buildings'
    if northing < 2048:
        return 'hung-hom-buildings'
    if northing < 3328:
        return 'to-kwa-wan-buildings'
    return 'kowloon-city-buildings'


def checksum(value):
    payload = json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()
    return hashlib.sha256(payload).hexdigest()


def load_interchange_plan(buildings):
    plan_path = ROOT/'Data/diamond-hill-interchange.json'
    map_data = json.loads((ROOT/'Data/cross-harbour.json').read_bytes())
    roads = {r['id']: r for r in map_data['roads'] if r['id'] in DIAMOND_HILL_PTI_ROADS}
    if not roads and not plan_path.exists():
        return None
    if set(roads) != DIAMOND_HILL_PTI_ROADS or not plan_path.is_file():
        raise ValueError('Diamond Hill interchange requires all three roads and Data/diamond-hill-interchange.json')
    plan = json.loads(plan_path.read_bytes())
    metadata = plan['metadata']
    plaza, = [b for b in buildings if b['id'] == PLAZA_HOLLYWOOD_ID]

    if (metadata['building_object_id'] != PLAZA_HOLLYWOOD_ID or
            metadata['upper_layout_sha256'] != checksum([plaza['rings'], plaza['roof'], plaza['height']]) or
            metadata['roads_sha256'] != checksum(roads) or
            metadata['floor_m'] != 0 or not 4.5 < metadata['clear_height_m'] < plaza['height']):
        raise ValueError('Recompile the Diamond Hill interchange plan after updating its surveyed roads or building')
    return plan


def validate_kwun_tong_station_supports(buildings):
    error = 'Recompile the Kwun Tong town layout with the reviewed station shell and both supports'
    stations = [building for building in buildings if building['id'] == KWUN_TONG_STATION_ID]
    if len(stations) != 1:
        raise ValueError(error)
    station = stations[0]
    geometry = [station.get(field) for field in KWUN_TONG_STATION_GEOMETRY_FIELDS]
    # Use the reviewed layout so the rebuild retains the station's lower road openings.
    if station.get('open_top_support') or checksum(geometry) != KWUN_TONG_STATION_GEOMETRY_SHA256:
        raise ValueError(error)


def load_reviewed_buildings():
    filename = 'kowloon_infill_building_inputs.py'
    # Blender MCP may provide the compiled filename without setting __file__.
    sibling = Path(sys._getframe().f_code.co_filename).resolve().with_name(filename)
    if not sibling.is_file():
        sibling = ROOT / 'Tools' / filename
    spec = importlib.util.spec_from_file_location('kowloon_infill_building_inputs', sibling)
    inputs = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(inputs)
    return inputs.read_reviewed_layout(ROOT / 'Data', area=KOWLOON_AREA)['buildings']


def build(*, material_suffix=''):
    global city_scene, previous_scene
    if KOWLOON_INFILL or KOWLOON_AREA:
        buildings = load_reviewed_buildings()
    else:
        buildings = json.loads((ROOT / ('Data/kwun-tong-town-layout.json' if KWUN_TONG_TOWN else 'Data/kwun-tong-layout.json' if KWUN_TONG else 'Data/east-kowloon-layout.json' if EAST_KOWLOON else 'Data/west-coast-layout.json' if WEST_COAST else 'Data/tsuen-wan-layout.json' if TSUEN_WAN else 'Data/kwai-chung-layout.json' if KWAI_CHUNG else 'Data/lai-chi-kok-layout.json' if NORTHWEST else 'Data/west-kowloon-layout.json' if WEST else 'Data/kowloon-north-layout.json' if NORTH else 'Data/island-building-layout.json' if ISLAND else 'Data/building-layout.json')).read_text())['buildings']
    if KWUN_TONG_TOWN:
        validate_kwun_tong_station_supports(buildings)
    interchange_plan = load_interchange_plan(buildings) if EAST_KOWLOON else None
    previous_scene = bpy.context.window.scene
    scene_name = 'CSDI_KowloonArea' if KOWLOON_AREA else 'CSDI_KowloonInfill' if KOWLOON_INFILL else 'CSDI_KwunTongTown' if KWUN_TONG_TOWN else 'CSDI_KwunTong' if KWUN_TONG else 'CSDI_EastKowloon' if EAST_KOWLOON else 'CSDI_WestCoast' if WEST_COAST else 'CSDI_TsuenWan' if TSUEN_WAN else 'CSDI_KwaiChung' if KWAI_CHUNG else 'CSDI_LaiChiKok' if NORTHWEST else 'CSDI_KowloonWest' if WEST else 'CSDI_KowloonNorth' if NORTH else 'CSDI_Island' if ISLAND else 'CSDI_Kowloon'
    city_scene = bpy.data.scenes.get(scene_name) or bpy.data.scenes.new(scene_name)
    assert all(o.name.startswith(('District','Collision')) for o in city_scene.objects)
    for obj in list(city_scene.objects):
        mesh = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        if mesh.users == 0: bpy.data.meshes.remove(mesh)
    bpy.context.window.scene = city_scene
    atlas = bpy.data.images.load(str(ROOT / 'Assets/Textures/building-facades.png'), check_existing=True)
    atlas.pack()
    materials = []
    for index, tint in enumerate([(1,1,1),(.82,.88,.88),(1,.91,.79),(.86,.91,.86)]):
        material = bpy.data.materials.get('CSDI_facade_' + str(index)) or bpy.data.materials.new('CSDI_facade_' + str(index))
        material.use_nodes = True
        nodes = material.node_tree.nodes
        nodes.clear()
        bsdf = nodes.new('ShaderNodeBsdfPrincipled')
        material.node_tree.links.new(bsdf.outputs['BSDF'], nodes.new('ShaderNodeOutputMaterial').inputs['Surface'])
        bsdf.inputs['Roughness'].default_value = .87
        texture = nodes.new('ShaderNodeTexImage'); texture.image = atlas
        mix = nodes.new('ShaderNodeMixRGB'); mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1
        mix.inputs[2].default_value = (*tint, 1)
        material.node_tree.links.new(texture.outputs['Color'], mix.inputs[1])
        material.node_tree.links.new(mix.outputs[0], bsdf.inputs['Base Color'])
        materials.append(material)
    roof = bpy.data.materials.new('CSDI_roof_concrete' + material_suffix); roof.diffuse_color = (.25,.28,.27,1)
    roof.use_nodes = True; roof_bsdf = next(n for n in roof.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    roof_bsdf.inputs['Base Color'].default_value = (.25,.28,.27,1)
    roof_bsdf.inputs['Roughness'].default_value = .95
    materials.append(roof)
    shop = bpy.data.materials.new('CSDI_shopfront' + material_suffix); shop.use_nodes = True
    texture = shop.node_tree.nodes.new('ShaderNodeTexImage')
    texture.image = bpy.data.images.load(str(ROOT/'Assets/Textures/cafe-storefront.png'),check_existing=True); texture.image.pack()
    shop_bsdf = next(n for n in shop.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    shop.node_tree.links.new(texture.outputs['Color'],shop_bsdf.inputs['Base Color'])
    shop_bsdf.inputs['Roughness'].default_value = .8
    materials.append(shop)
    variety=shop.copy(); variety.name='CSDI_shopfront_variety' + material_suffix
    next(n for n in variety.node_tree.nodes if n.type=='TEX_IMAGE').image=bpy.data.images.load(str(ROOT/'Assets/Textures/shopfront-variety.png'),check_existing=True)
    next(n for n in variety.node_tree.nodes if n.type=='TEX_IMAGE').image.pack()
    materials.append(variety)
    chunks = {}
    for b in buildings:
        key = tuple(math.floor(v/128) for v in b['center'])
        if key not in chunks:
            chunks[key] = ([], [], [], [], [], []) # visual vertices/faces/UVs/materials, collision vertices/faces
        vertices, faces, uvs, indices, cv, cf = chunks[key]
        ox, oz = key[0]*128, key[1]*128
        roof_height = b['height']
        interchange = interchange_plan if b['id'] == PLAZA_HOLLYWOOD_ID else None
        support_rings = interchange['support_rings'] if interchange else b.get('underpass_supports', ())
        base_height = interchange['metadata']['clear_height_m'] if interchange else b.get('base_height',0.0)
        height = roof_height-base_height
        assert height>0, f"Building {b['id']} must rise above its supported base"
        def vertex(p, h): return (p[0]-ox, -p[1]+oz, base_height+h)
        def face(points, uv, material):
            start = len(vertices); vertices.extend(points)
            faces.append(tuple(range(start, start+len(points)))); uvs.extend(uv); indices.append(material)
        def collision(points):
            start = len(cv); cv.extend(points); cf.append(tuple(range(start, start+len(points))))
        style = b['style']
        u0 = .5 if style in (1,3) else 0
        v0 = .5 if style in (0,1) else 0
        for ring_index, ring in enumerate(b['rings']):
            for edge_index, (a, end) in enumerate(zip(ring, ring[1:]+ring[:1])):
                width = math.dist(a,end)
                if width < .015: continue
                collision([vertex(end,0), vertex(a,0), vertex(a,height), vertex(end,height)])
                base = 3.3 if not support_rings and ring_index==0 and b['frontage'][edge_index] and height>8 and b['id']%3!=1 else 0
                if base:
                    for col in range(max(1,math.ceil(width/10))):
                        start, finish = col*10, min(width,(col+1)*10)
                        p = [a[d]+(end[d]-a[d])*start/width for d in (0,1)]
                        q = [a[d]+(end[d]-a[d])*finish/width for d in (0,1)]
                        span = (finish-start)/10
                        variant=(b['id']+edge_index+col)%5
                        u,v=(variant%2)*.5,(variant//2)*.5
                        uv=[(span,0),(0,0),(0,1),(span,1)] if variant==4 else [(u+.002+.496*span,v+.002),(u+.002,v+.002),(u+.002,v+.498),(u+.002+.496*span,v+.498)]
                        # Recess into the existing footprint; the sill/lintel stay on its boundary.
                        inset=[-(end[1]-a[1])/width*.18,(end[0]-a[0])/width*.18]
                        ip=[p[d]+inset[d] for d in (0,1)]; iq=[q[d]+inset[d] for d in (0,1)]
                        face([vertex(iq,0),vertex(ip,0),vertex(ip,base),vertex(iq,base)],uv,5 if variant==4 else 6)
                        for outer,inner in [(p,ip),(q,iq)]:
                            face([vertex(outer,0),vertex(inner,0),vertex(inner,base),vertex(outer,base)],[(0,0)]*4,4)
                        for h in (0,base):
                            face([vertex(p,h),vertex(q,h),vertex(iq,h),vertex(ip,h)],[(0,0)]*4,4)
                columns, rows = max(1,math.ceil(width/6)), max(1,math.ceil((height-base)/6.4))
                for col in range(columns):
                    start, finish = col*6, min(width,(col+1)*6)
                    p = [a[d]+(end[d]-a[d])*start/width for d in (0,1)]
                    q = [a[d]+(end[d]-a[d])*finish/width for d in (0,1)]
                    for row in range(rows):
                        lo, hi = base+row*6.4, min(height,base+(row+1)*6.4)
                        u1 = u0+.002+.496*(finish-start)/6
                        v1 = v0+.002+.496*(hi-lo)/6.4
                        assert u0 < u1 <= u0+.5 and v0 < v1 <= v0+.5
                        face([vertex(q,lo),vertex(p,lo),vertex(p,hi),vertex(q,hi)],
                             [(u0+.002,v0+.002),(u1,v0+.002),(u1,v1),(u0+.002,v1)], b['id']%4)
                # Open supports meet the tower underside directly, without a parapet overlapping its facade.
                if not b.get('open_top_support',False):
                    face([vertex(end,height),vertex(a,height),vertex(a,height+.55),vertex(end,height+.55)], [(0,0)]*4, 4)
                    face([vertex(a,height),vertex(end,height),vertex(end,height+.55),vertex(a,height+.55)], [(0,0)]*4, 4)
        if support_rings:
            # Keep the original upper envelope and support it on walls outside the surveyed lanes.
            for support in support_rings:
                for ring in support:
                    for a, end in zip(ring, ring[1:]+ring[:1]):
                        if math.dist(a,end)<.015:continue
                        wall = [vertex(end,-base_height),vertex(a,-base_height),vertex(a,0),vertex(end,0)]
                        face(wall,[(0,0)]*4,4)
                        collision(wall)
        if base_height>0:
            # Podium undersides and tower support faces come from source-backed footprints.
            for triangle in b['roof']:
                points = [vertex(p,0) for p in triangle]
                face(points, [(0,0)]*3, 4); collision(points)
        if not b.get('open_top_support',False):
            for triangle in b['roof']:
                points = [vertex(p,height) for p in reversed(triangle)]
                face(points, [(0,0)]*3, 4); collision(points)
        if not b.get('open_top_support',False) and b['roof_clearance']>3 and height>12 and b['id']%3==0:
            # Small rooftop plant rooms add depth without changing the surveyed main massing.
            x,z = b['center']
            corners = [[x-1.5,z-1],[x+1.5,z-1],[x+1.5,z+1],[x-1.5,z+1]]
            face([vertex(p,height+1.7) for p in reversed(corners)],[(0,0)]*4,4)
            for a,end in zip(corners,corners[1:]+corners[:1]):
                face([vertex(end,height),vertex(a,height),vertex(a,height+1.7),vertex(end,height+1.7)],[(0,0)]*4,4)
    for key, (vertices, faces, uvs, indices, cv, cf) in chunks.items():
        for prefix, verts, fs in [('District',vertices,faces),('Collision',cv,cf)]:
            mesh = bpy.data.meshes.new(f'{prefix}_{key[0]}_{key[1]}')
            mesh.from_pydata(verts, [], fs); mesh.update()
            obj = bpy.data.objects.new(mesh.name, mesh); city_scene.collection.objects.link(obj)
            obj.location = (key[0]*128, -key[1]*128, 0)
            if prefix == 'District':
                for m in materials: mesh.materials.append(m)
                layer = mesh.uv_layers.new(name='UVMap')
                for loop, uv in zip(layer.data, uvs): loop.uv = uv
                for polygon, index in zip(mesh.polygons,indices): polygon.material_index = index
    print(f'BLENDER_CITY_READY: {len(buildings)} building parts, {len(chunks)} spatial chunks, {sum(len(c[1]) for c in chunks.values())} visual faces')
    bpy.context.window.scene = previous_scene


def export(only_assets=None):
    current_scene = bpy.context.window.scene
    try:
        bpy.context.window.scene = city_scene
        # Keep each offline GLB below 100 MB.
        # Split on an existing 128 m chunk boundary, without changing geometry.
        if EAST_KOWLOON:
            eastern_assets = {obj.name: east_building_asset(obj.location.x, obj.location.y)
                              for obj in city_scene.objects}
            occupied_assets = set(eastern_assets.values())
            assets = [asset for asset in EAST_ASSETS if asset in occupied_assets]
        else:
            assets = ([ASSET] if KWUN_TONG or KWUN_TONG_TOWN or WEST_COAST else ['tsuen-wan-buildings','tsuen-wan-west-buildings','kwai-chung-north-buildings'] if TSUEN_WAN else ['kwai-chung-buildings','kwai-chung-east-buildings','lai-king-buildings'] if KWAI_CHUNG else ['lai-chi-kok-west-buildings','lai-chi-kok-buildings','cheung-sha-wan-buildings'] if NORTHWEST else ['west-kowloon-buildings','tai-kok-tsui-buildings','sham-shui-po-west-buildings','sham-shui-po-east-buildings'] if WEST else ['yau-ma-tei-buildings','mong-kok-buildings'] if NORTH else [ASSET,'central-buildings'] if ISLAND else [ASSET])
        if only_assets is not None:
            selected_assets = set(only_assets)
            if selected_assets.difference(assets):
                raise ValueError(f'Unknown or empty building export groups: {sorted(selected_assets.difference(assets))}')
            assets = [asset for asset in assets if asset in selected_assets]
        for asset in assets:
            bpy.ops.object.select_all(action='DESELECT')
            for obj in city_scene.objects:
                if EAST_KOWLOON:
                    if asset == eastern_assets[obj.name]: obj.select_set(True)
                elif TSUEN_WAN:
                    district='kwai-chung-north-buildings' if obj.location.x >= -5632 else 'tsuen-wan-west-buildings' if obj.location.x < -6784 else 'tsuen-wan-buildings'
                    if asset==district:obj.select_set(True)
                elif KWAI_CHUNG:
                    district=('kwai-chung-buildings' if obj.location.x < -4864 else 'kwai-chung-east-buildings') if obj.location.y >= 6656 else 'lai-king-buildings'
                    if asset==district:obj.select_set(True)
                elif NORTHWEST:
                    district='lai-chi-kok-west-buildings' if obj.location.x < -3456 else 'lai-chi-kok-buildings' if obj.location.x < -2304 else 'cheung-sha-wan-buildings'
                    if asset==district:obj.select_set(True)
                elif WEST:
                    district=('sham-shui-po-west-buildings' if obj.location.x < -1024 else 'sham-shui-po-east-buildings') if obj.location.y>=3328 else 'tai-kok-tsui-buildings' if obj.location.y>=1920 else 'west-kowloon-buildings'
                    if asset==district:obj.select_set(True)
                elif NORTH:
                    if (obj.location.y >= 2304)==(asset=='mong-kok-buildings'):obj.select_set(True)
                elif not ISLAND or (obj.location.x < -384)==(asset=='central-buildings'):obj.select_set(True)
            bpy.ops.export_scene.gltf(filepath=str(ROOT/'Assets/Models'/f'{asset}.glb'),
                                      export_format='GLB', use_selection=True, use_active_scene=True, export_yup=True)
        bpy.data.libraries.write(str(ROOT/'Art'/f'{ASSET}.blend'), {city_scene}, fake_user=True, compress=True)
        print('BLENDER_CITY_EXPORTED:',ASSET,'and editable blend')
    finally:
        bpy.context.window.scene = current_scene


if __name__ == '__main__':
    saved_scene=bpy.context.window.scene
    only_assets=globals().get('BUILDING_ASSETS')
    if only_assets is not None:
        only_assets=set(only_assets)
    # Keep the published material labels when exporting just one eastern group.
    material_suffix=''
    if EAST_KOWLOON and only_assets=={'wong-tai-sin-buildings'}:
        material_suffix='.001'
    if EAST_KOWLOON and only_assets=={'kai-tak-buildings'}:
        material_suffix='.007'
    try:
        build(material_suffix=material_suffix)
        export(only_assets)
    finally:
        bpy.context.window.scene=saved_scene
