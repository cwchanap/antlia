"""Run via Blender MCP with ROOT set to the project directory. Metres, +Y forward, Z up."""
from pathlib import Path
from math import cos, sin, pi, radians
import bpy
from mathutils import Vector
import numpy as np

root = Path(ROOT)
tau = 2*pi
ink, alloy, ivory, wine, glass, seat, vent, gold, cement, teal, hazard, cloth, rubber, signal, paper, tile = range(16)
ice, amber, ruby, lcd = range(16, 20)


def finishes():
    """Pack the final albedos in the blend so the GLB needs no external dependencies."""
    rng = np.random.default_rng(1024)
    size = 256
    v, u = np.mgrid[:size, :size] / size
    # Extrude edges into a gutter for minification on distant street furniture.
    u, v = [np.clip((a-.03)/.94, 0, 1) for a in (u, v)]
    atlas = np.ones((size*4, size*4, 4), dtype=np.float32)

    def rgb(hexcode):
        return np.array(list(bytes.fromhex(hexcode)))

    def put(index, base, grain=0, modulation=0):
        c = rgb(base) if isinstance(base, str) else base
        noise = rng.normal(0, grain, u.shape) + modulation
        y, x = divmod(index, 4)
        atlas[y*size:(y+1)*size, x*size:(x+1)*size, :3] = np.clip(c+noise[..., None], 0, 255)/255

    def blend(a, b, mask):
        return rgb(a)+(rgb(b)-rgb(a))*mask[..., None]

    put(ink, '172125', 2)
    put(alloy, 'abb5b3', 3, rng.normal(0, 5, (size, 1))+16*sin_wave(v*2))
    put(ivory, 'e4d6b3', 2, v*12)
    put(wine, '931b20', 3, 26*v)
    # Tinted windows with a low city reflection and a gradient up to the sky.
    skyline = rng.uniform(.12, .44, 34)[(u*33).astype(int)]
    reflection = 8*(v > skyline)+13*((u-v*.32) % .66 < .12)+5*((u-v*.32) % .66 < .16)
    put(glass, blend('0c171d', '50727b', v**1.6), 1, reflection-14*((v > .92) | (u < .025) | (u > .975)))
    put(seat, '354144', 8, 6*sin_wave(72*u)*sin_wave(72*v))
    put(vent, blend('151d1e', '4b5554', ((u*22 % 1-.5)**2+(v*16 % 1-.5)**2) > .15), 4)
    put(gold, 'ecaa3f', 3, v*16)
    streaks = rng.normal(0, 6, (1, size))
    stains = sum(np.roll(streaks, i, axis=1) for i in range(9))*.45
    put(cement, 'b3b2a6', 10, (stains-16)*v**3-17*(v < .04)-12*(u < .02))
    put(teal, blend('186663', 'ede2bd', (u*9 % 1) < .21), 5, 18*sin_wave(9*u))
    put(hazard, blend('252626', 'ffbf32', (v*6-u*.76) % 1 < .52), 4)
    put(cloth, blend('ad3329', 'f7dca6', (u*9 % 1) < .21), 5, 18*sin_wave(9*u))
    put(rubber, '292e2e', 4, 5*sin_wave(32*u))
    put(signal, '176462', 3, 16*v)
    timetable = blend('e9e4d5', '637574', (v*19 % 1 < .17) & (u > .1) & (u < .89) & (u % .26 > .04))
    timetable[v > .82] = rgb('a82627')
    timetable[(u > .12) & (u < .19) & (v < .78) & (v > .12)] = rgb('258681')
    put(paper, timetable, 3)
    put(tile, 'adc5b9', 4, -32*((u*10 % 1 < .04) | (v*3 % 1 < .05)).astype(float)-32*(1-v)**3)

    img = bpy.data.images.new("Fleet finishes", width=size*4, height=size*4, alpha=False)
    img.pixels.foreach_set(atlas.ravel())
    img.pack()
    mats = []
    for name, hue in [('Transit finishes', None), ('Daylight', 'fff1ce'), ('Indicator', 'ff9216'),
                      ('Tail lens', 'ff2719'), ('Instrument', '69ebca')]:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        mat.use_backface_culling = True
        shader = mat.node_tree.nodes.get('Principled BSDF')
        if hue:
            color = (*((rgb(hue)/255)**2.2), 1)
            shader.inputs['Base Color'].default_value = color
            shader.inputs['Emission Color'].default_value = color
            shader.inputs['Emission Strength'].default_value = 1.25
        else:
            tex = mat.node_tree.nodes.new('ShaderNodeTexImage')
            tex.image = img
            tex.location = (-460, 290)
            mat.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
            shader.inputs['Roughness'].default_value = .48
            shader.inputs['Metallic'].default_value = .12
        mats.append(mat)
    return mats


def sin_wave(x):
    return np.sin(tau*x)


# A part has one shared atlas surface, plus only the lamp colours it uses.
def face(points, finish, uv=None):
    n = len(vertices)
    vertices.extend(tuple(p) for p in points)
    faces.append(range(n, len(vertices)))
    surfaces.append(max(0, finish-15))
    y, x = divmod(finish % 16, 4)
    if uv is None:
        uv = [(0, 0), (1, 0), (1, 1), (0, 1)]
    coords.extend(((x+.03+.94*s)/4, (y+.03+.94*t)/4) for s, t in uv)


def part(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    assert not mesh.validate(), name
    mesh.uv_layers.new().data.foreach_set('uv', np.array(coords, dtype='f').ravel())
    palette = sorted(set(surfaces))
    for i in palette:
        mesh.materials.append(materials[i])
    mesh.polygons.foreach_set('material_index', [palette.index(i) for i in surfaces])
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    obj.select_set(True)
    vertices.clear()
    faces.clear()
    surfaces.clear()
    coords.clear()


def box(p, size, finish):
    center = Vector(p)
    x, y, z = [Vector(axis)*length*.5 for axis, length in zip(((1,0,0), (0,1,0), (0,0,1)), size)]
    for a, b, c in [(x, z, -y), (y, z, x), (x, y, z)]:
        for s in (-1, 1):
            q = center+c*s
            face([q-s*a-b, q+s*a-b, q+s*a+b, q-s*a+b], finish)


def extrude(ring, depth, finish, uv):
    # Points run anticlockwise looking at the first cap.
    back = [p+depth for p in ring]
    face(ring, finish, uv)
    face(back[::-1], finish, uv[::-1])
    for i in range(len(ring)):
        face([ring[i-1], back[i-1], back[i], ring[i]], finish)


def panel(p, w, d, h, r, finish):
    """Radiused front and rear bezel in the XZ plane."""
    x, y, z = p
    ring, uv = [], []
    for j, (sx, sz) in enumerate([(1,1), (-1,1), (-1,-1), (1,-1)]):
        for k in range(4):
            a = (j+k/3)*pi/2
            u, v = sx*(w/2-r)+r*cos(a), sz*(h/2-r)+r*sin(a)
            ring.append(Vector((x+u, y-d/2, z+v)))
            uv.append((.5+u/w, .5+v/h))
    extrude(ring, Vector((0,d,0)), finish, uv)


def rod(a, b, r, finish, n=10):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    u = axis.orthogonal().normalized()
    v = u.cross(axis)
    uv = [(cos(tau*i/n), sin(tau*i/n)) for i in range(n)]
    extrude([a+r*(u*x+v*y) for x, y in uv], b-a, finish, [(.5+x*.5, .5+y*.5) for x, y in uv])


def disc(x, y, z, r, finish, d=.008, n=32):
    rod((x,y-d/2,z), (x,y+d/2,z), r, finish, n)


def coach():
    # Recessed windscreens, rubber seals and twin wiper linkages.
    panes=[]
    for s in (-1, 1):
        for z, h in [(1.89,.91), (3.35,1.2)]:
            for edge in (-1,1):
                box((edge*1.194,s*5.213,z),(.069,.127,h+.03),ink)
                box((0,s*5.226,z+edge*h/2),(2.39,.084,.06),rubber)
            panes.append([(-x*s,5.254*s,z+dz*h/2) for x,dz in [(-1.18,-1),(1.18,-1),(1.18,1),(-1.18,1)]])
            box((0,s*5.28,z),(.029,.024,h),ink)
        box((0,s*5.307,1.41),(2.34,.045,.105),wine)
        box((0,s*5.305,3.97),(2.31,.04,.047),wine)
        for i in (-1, 1):
            panel((i*.96,s*5.36,4.08),.22,.035,.085,.035,ink)
            panel((i*.96,s*5.387,4.08),.168,.023,.048,.022,amber if s>0 else ruby)
        x = s*.565
        rod((x-.28,5.314,1.46),(x+.09,5.315,1.63),.014,ink)
        rod((x-.32,5.33,1.61),(x+.41,5.33,1.66),.019,rubber)
        disc(x-.28,5.34,1.46,.034,alloy)
        # Split lamp pods and chrome surround.
        panel((s*.917,5.365,.978),.52,.068,.285,.078,alloy)
        panel((s*.917,5.406,.978),.49,.027,.245,.066,ink)
        for dx in (.77,.947):
            disc(s*dx,5.43,.987,.087,alloy,.024)
            disc(s*dx,5.449,.987,.064,ice,.018)
        panel((s*1.096,5.439,.984),.078,.03,.152,.024,amber)
        panel((s*1.046,-5.383,1.014),.218,.095,.616,.079,ink)
        for z, finish in [(.82,alloy),(1.0,wine),(1.18,amber)]:
            disc(s*1.046,-5.439,z,.082,alloy)
            disc(s*1.046,-5.45,z,.067,finish,.016)
        box((s*.953,-5.345,1.685),(.18,.055,.44),wine)
        box((s*.953,-5.384,1.685),(.112,.03,.382),wine)
        # Case and two-section mirror.
        box((s*1.68,4.8,1.917),(.128,.016,.325),glass)
        box((s*1.68,4.78,1.843),(.138,.016,.015),ink)
        box((s*1.68,4.995,1.965),(.12,.03,.037),gold)
        for a,b in zip([-5,-3.7,-2.2,-.7,.8,2.3,3.8],[-3.7,-2.2,-.7,.8,2.3,3.8,5]):
            for z,h in [(3.346,1.106),(1.89,.9)]:
                # Never bridge either entrance with a fixed panel.
                lo, hi = a+.042,b-.042
                if s < 0 and z < 2:
                    if b == .8: hi = -.18
                    if a == .8: lo = 1.08
                    if b == 3.8: hi = 3.57
                    if a == 3.8: continue
                mid = (lo+hi)*.5
                for edge in (-1,1):
                    box((s*1.23,mid,z+edge*h/2),(.044,hi-lo,.056),ink)
                    box((s*1.23,mid+edge*(hi-lo)/2,z),(.044,.035,h),rubber)
                panes.append([(s*1.24,mid+dy*s*(hi-lo)/2,z+dz*h/2)
                              for dy,dz in [(-1,-1),(1,-1),(1,1),(-1,1)]])
                box((s*1.255,mid,z+h*.295),(.015,hi-lo,.027),ink)
        for a,b in ([(-5.22,5.22)] if s>0 else [(-5.22,-.18),(1.08,3.57),(4.83,5.22)]):
            for z,h,finish in [(1.392,.065,wine),(1.334,.017,gold)]:
                box((s*1.26,(a+b)/2,z),(.018,b-a,h),finish)
        for y in [-4.9,-3.18,-1.52,1.86,3.32,5]:
            box((s*1.263,y,1.185),(.032,.215,.085),rubber)
            box((s*1.288,y,1.185),(.028,.153,.057),amber)
        # Fleet stripe with a fan of overlapping sun rays on the side route board.
        box((s*1.282,-.70,2.56),(.017,4.99,.263),wine)
        for i in range(6):
            y = -2.96+i*.177
            rod((s*1.302,y,2.455),(s*1.302,y+.247,2.665),.029,gold if i%2 else ivory,6)
        box((s*1.296,-.101,2.451),(.012,3.76,.023),gold)
        # A live service-number blind ahead of the side running board.
        box((s*1.273,3.031,2.561),(.049,1.47,.326),alloy)
        box((s*1.305,3.031,2.561),(.024,1.417,.29),ink)
        # Stainless wheel arch lips, separate access doors and quarter-turn catches.
        for axle in (3,-2.5,-3.85):
            for i in range(20):
                def arch(t):
                    return (s*1.269,axle+.578*cos(t*pi/20),.55+.578*sin(t*pi/20))
                rod(arch(i),arch(i+1),.029,alloy,6)
        for y in (-.736,1.706):
            for edge in (-1,1):
                box((s*1.267,y+edge*.41,.954),(.014,.019,.568),rubber)
                box((s*1.267,y,.954+edge*.283),(.016,.82,.017),rubber)
            box((s*1.275,y,1.128),(.025,.173,.064),ink)
            box((s*1.295,y,1.146),(.024,.13,.019),alloy)
        for y in (-4.72,-1.71):
            box((s*1.257,y,.99),(.019,.662,.342),rubber)
            for i in range(5):
                box((s*1.275,y,.866+i*.061),(.035,.613,.026),alloy)
    panel((0,5.368,1.051),1.22,.058,.291,.052,alloy)
    panel((0,5.411,1.051),1.16,.035,.244,.044,vent)
    for i in range(3):
        box((0,5.436,.984+.067*i),(1.142,.025,.019),alloy)
    disc(0,5.464,1.059,.105,wine)
    disc(0,5.471,1.059,.07,gold)
    panel((0,5.389,.821),.639,.038,.185,.024,ink)
    panel((0,-5.37,.552),2.3,.107,.204,.06,rubber)
    for s in (-1,1):
        box((0,s*5.427,.516),(2.108,.021,.035),alloy)
        for x in (-.91,.91):
            panel((x,s*5.434,.589),.211,.02,.054,.02,amber if s>0 else ruby)
    panel((0,-5.423,1.026),1.57,.045,.626,.064,alloy)
    panel((0,-5.45,1.026),1.497,.019,.57,.053,vent)
    for i in range(7):
        box((0,-5.475,.786+i*.077),(1.455,.032,.021),rubber)
    panel((0,-5.346,1.879),1.47,.095,.77,.055,vent)
    for i in range(10):
        box((0,-5.411,1.58+i*.068),(1.384,.046,.025),alloy)
    panel((0,-5.451,.571),.584,.028,.15,.013,gold)
    # Low roof vents stay inside the roof clearance of the driving model.
    box((0,-2.12,4.29),(1.72,3.09,.034),alloy)
    for y in (-3.16,-2.12,-1.08):
        box((0,y,4.313),(1.6,.875,.021),vent)
        for i in range(9):
            box((0,y-.371+.093*i,4.336),(1.58,.027,.027),ivory)
    part('Coachwork')
    for pane in panes:
        face(pane,glass)
    part('WindowFilm')
    tint=materials[0].copy()
    tint.name='Solar film'
    tint.node_tree.nodes['Principled BSDF'].inputs['Alpha'].default_value=.44
    tint.surface_render_method='BLENDED'
    scene.objects['WindowFilm'].data.materials[0]=tint
    for s in (-1,1):
        disc(s*1.046,-5.466,1.0,.067,ruby)
        box((s*.953,-5.405,1.685),(.105,.019,.381),ruby)
    panel((0,-5.312,3.886),.551,.043,.062,.024,ruby)
    part('BrakeLenses')
    for s in (-1,1):
        disc(s*1.046,-5.466,.82,.067,ice)
    part('ReversingLenses')
    for y in (.45,4.2):
        box((-1.289,y,2.326),(.091,1.109,.026),ice)
        for j in range(3):
            box((-1.27+.32*j,y,.346+j*.15),(.012,1.05,.02),ice)
    part('BoardingLamps')

    # Hub origin is the centre of the outer tyre face, X points outboard.
    for x,r,f in [(0,.335,rubber),(.019,.296,alloy),(.038,.237,ink),(.054,.165,alloy),(.07,.084,wine)]:
        rod((x-.014,0,0),(x+.014,0,0),r,f,36)
    for i in range(10):
        a = tau*i/10
        for x,r,radius,finish in [(.063,.129,.019,ink),(.044,.205,.033,alloy)]:
            y,z = r*cos(a),r*sin(a)
            rod((x-.013,y,z),(x+.012,y,z),radius,finish,8)
    for i in range(40):
        def bead(t,r):
            return (-.017,r*cos(tau*t/40),r*sin(tau*t/40))
        rod(bead(i,.475),bead(i+1,.475),.012,rubber,5)
        rod(bead(i,.38),bead(i+1,.38),.008,seat,5)
    part('Hub')

    box((-.044,0,.24),(.014,.46,1.31),glass)
    for z in (-.405,.728):
        box((-.057,0,z),(.014,.491,.049),gold)
    for z in (-.828,-.785,-.742):
        box((-.032,0,z),(.018,.498,.024),rubber)
    for y in (-.226,.226):
        box((-.058,y,.24),(.016,.025,1.31),ink)
    part('DoorTrim')


def saloon():
    # Floor skins match the structural cut-outs in model_assets.bus().
    box((.445,0,.65),(1.55,10.56,.02),rubber)
    for start,end in ((-5.22,-.15),(1.05,3.6),(4.8,5.22)):
        box((-.75,(start+end)/2,.65),(.84,end-start,.02),rubber)
    box((-.445,0,2.53),(1.55,10.56,.02),rubber)
    for start,end in ((-5.28,.55),(3.55,5.28)):
        box((.77,(start+end)/2,2.53),(.88,end-start,.02),rubber)
    # Ten risers up the offside. Continue the rails around the upper opening,
    # leaving a level landing and a clear turn into the aisle at each end.
    for i in range(10):
        y=.95+i*.26
        z=.66+(i+1)*.188
        box((.75,y+.13,z-.094),(.84,.26,.188),seat)
        box((.75,y+.022,z+.003),(.84,.044,.006),gold)
        box((.75,y-.002,z-.063),(.32,.006,.018),ice)
        if i:
            box((.75,y+.13,(z-.188+.66)/2),(.826,.259,z-.188-.66),signal)
    for x in (.354,1.139):
        rod((x,.84,1.48),(x,3.54,3.391),.025,gold)
        for i in (0,3,6,9):
            y=1.02+i*.26
            rod((x,y,.84+i*.188),(x,y,1.61+i*.184),.019,alloy)
    rod((1.16,.57,2.515),(1.16,.57,3.42),.02,gold)
    for y in (.57,1.55,2.52,3.49):
        rod((.34,y,2.515),(.34,y,3.42),.02,gold)
    for z in (2.97,3.42):
        rod((.34,.57,z),(.34,3.49,z),.024,gold)
        rod((.34,.57,z),(1.16,.57,z),.024,gold)
    box((.75,.573,2.72),(.82,.035,.36),signal)
    # Feet lie .433 m below each seat origin. Both decks share the same seat pitch.
    for floor in (.66,2.54):
        upper=floor>2
        z=floor+.433
        for side in (-1,1):
            for row in range(10):
                y=4.48-row*.965
                if side>0 and row<=4 or not upper and side<0 and row in (0,1,4,5):
                    continue
                box((side*.72,y,floor+.18),(.078,.27,.36),alloy)
                box((side*.72,y,floor+.019),(.26,.32,.038),ink)
                x=side*.735
                panel((x,y-.186,z+.284),.831,.115,.633,.093,signal)
                panel((x,y-.12,z+.329),.774,.038,.512,.074,seat)
                box((x,y-.096,z+.397),(.744,.018,.03),gold)
                box((x,y-.095,z+.124),(.012,.021,.46),rubber)
                for dx in (-.192,.192):
                    panel((x+dx,y-.171,z+.588),.323,.156,.132,.047,signal)
                    box((x+dx,y-.085,z+.603),(.262,.027,.075),ivory)
                box((x,y+.022,z-.038),(.83,.46,.087),seat)
            ceiling=3.98 if upper else 2.46
            for y in (-4,-2,0,2,4):
                if not upper and side>0 and y>=0:
                    continue
                # Recess the lights so they clear the stair landing and seated heads.
                box((side*.90,y,ceiling-.008),(.243,1.94,.016),ink)
                box((side*.90,y,ceiling-.019),(.146,1.8,.008),ice)
            # Keep the lower aisle clear through both doors and the stair landing.
            end=.42 if side>0 else 4.96
            rod((side*.327,-4.95,z+.919),(side*.327,end,z+.919),.021,gold)
            for y in (-4.44,-2.34,-.54,1.51,3.42,4.89):
                if y>end:
                    continue
                rod((side*.327,y,floor),(side*.327,y,z+.923),.02,gold)
                rod((side*.327,y,z+.39),(side*.327,y,z+.48),.027,ink)
            for i in range(7):
                y=-3.88+i*1.26
                if y+.08>end or (not upper and side<0 and (abs(y-.45)<.76 or abs(y-4.2)<.76)):
                    continue
                x=side*.327
                box((x,y,z+.858),(.021,.034,.121),rubber)
                for s in (-1,1):
                    rod((x,y,z+.798),(x,y+s*.079,z+.699),.011,gold,6)
                rod((x,y-.079,z+.699),(x,y+.079,z+.699),.012,ivory,6)
        if not upper:
            box((0,-5.089,z+.485),(2.375,.084,1.132),seat)
    # Line each vestibule and mount the payment pad on the forward handrail.
    for y in (.45,4.2):
        for side in (-1,1):
            edge=y+side*.531
            box((-.794,edge,1.553),(.826,.049,1.422),seat)
            rod((-1.102,edge,1.025),(-1.102,edge,2.239),.022,gold)
            rod((-1.102,edge,1.22),(-.46,edge,1.562),.022,gold)
            for h in (1.06,2.198):
                rod((-1.102,edge,h-.036),(-1.102,edge,h+.036),.029,rubber)
        box((-.758,y,2.314),(.119,.809,.03),ice)
    box((-.462,4.63,1.518),(.137,.23,.318),gold)
    box((-.54,4.63,1.518),(.027,.212,.302),ink)
    box((-.557,4.63,1.594),(.012,.173,.076),lcd)
    rod((-.566,4.63,1.468),(-.553,4.63,1.468),.056,teal,18)
    rod((-.572,4.63,1.468),(-.567,4.63,1.468),.036,gold,18)
    # Driver's station and fare equipment visible from the pavement.
    box((.734,4.61,.7385),(.88,1.29,.157),rubber)
    box((.734,4.492,.992),(.19,.32,.35),ink)
    panel((.734,4.284,1.568),.597,.118,.897,.085,ink)
    box((.734,4.492,1.214),(.581,.498,.088),rubber)
    panel((.62,5.026,1.494),1.125,.284,.259,.057,seat)
    panel((.697,4.966,1.631),.582,.224,.118,.051,ink)
    rod((.734,5,1.46),(.734,4.84,1.655),.052,rubber)
    def rim(t):
        return (.734+.198*cos(t),4.84+.102*sin(t),1.66+.172*sin(t))
    for i in range(24):
        rod(rim(tau*i/24),rim(tau*(i+1)/24),.016,rubber,8)
    rod((-.231,4.931,1.387),(-.231,4.931,2.315),.026,gold)
    panel((-.238,4.913,1.688),.232,.206,.369,.046,gold)
    panel((-.238,5.017,1.688),.207,.023,.329,.042,ink)
    box((-.238,5.039,1.753),(.155,.024,.091),signal)
    part('Saloon')


def cockpit():
    # All positions are relative to the driver's eye. Leave the road above the coaming clear.
    panel((0,1.089,-.68),2.87,.87,.398,.11,seat)
    panel((0,.881,-.652),2.65,.49,.244,.052,ink)
    panel((0,1.04,-.338),.94,.254,.336,.083,rubber)
    panel((0,.915,-.324),.871,.057,.269,.062,alloy)
    panel((0,.88,-.324),.858,.023,.26,.058,ink)
    panel((0,.852,-.321),.314,.026,.195,.024,seat)
    panel((0,.832,-.321),.302,.021,.181,.02,ink)
    box((0,.819,-.34),(.269,.003,.002),signal)
    for s in (-1,1):
        x = s*.288
        for y,r,finish in [(.864,.116,rubber),(.856,.108,alloy),(.846,.099,ink)]:
            disc(x,y,-.318,r,finish,.012,48)
        for i in range(31):
            a = radians(-125+250*i/30)
            def tick(r):
                return (x+r*sin(a),.834,-.318+r*cos(a))
            rod(tick(.071 if i%5==0 else .083),tick(.094),.0023 if i%5==0 else .0012,
                amber if i>=26 else lcd,6)
        disc(x,.808,-.318,.017,alloy)
        disc(x,.802,-.318,.011,ink)
        # Flush air vents.
        panel((s*.566,.99,-.408),.185,.139,.174,.025,rubber)
        panel((s*.566,.917,-.377),.16,.012,.095,.017,alloy)
        panel((s*.566,.907,-.377),.153,.011,.084,.016,ink)
        for i in range(5):
            box((s*.566,.896,-.412+i*.017),(.143,.015,.005),seat)
        box((s*.566,.882,-.376),(.025,.021,.009),alloy)
        for i in range(3):
            x = s*(.48+i*.065)
            panel((x,.792,-.441),.055,.057,.102,.008,rubber)
            panel((x,.753,-.437),.043,.024,.069,.006,wine if i==2 else seat)
            box((x,.74,-.421),(.023,.006,.005),amber if i==2 else lcd)
            for j in range(3):
                box((x,.74,-.452+j*.006),(.034,.006,.002),ink)
    # Smart-card terminal with a backlit concentric reader and confirmation lights.
    x = -.762
    rod((x,1.02,-.5),(x,1.02,-.1),.036,gold)
    panel((x,1.012,-.238),.263,.204,.431,.047,rubber)
    panel((x,.904,-.234),.249,.038,.414,.04,gold)
    panel((x,.875,-.224),.229,.029,.354,.03,ink)
    panel((x,.854,-.147),.198,.017,.118,.018,signal)
    for i in range(4):
        disc(x-.066+i*.044,.849,-.072,.007,lcd if i==0 else seat)
    for y,r,finish in [(.851,.078,seat),(.843,.065,gold),(.836,.06,ink)]:
        disc(x,y,-.306,r,finish)
    for i in range(3):
        r = .019+.011*i
        for j in range(-4,4):
            def wave(t):
                return (x-.019+r*cos(t*.2),.825,-.306+r*sin(t*.2))
            rod(wave(j),wave(j+1),.0026,lcd,5)
    for x in (-.958,1.345):
        box((x,1.5,.32),(.118,.154,2.37),rubber)
        box((x,1.408,.32),(.081,.05,2.37),ivory)
        box((x-.019,1.38,.32),(.009,.01,2.37),alloy)
    rod((-1.11,1.4,-.669),(-1.11,1.4,1.33),.029,gold)
    for z in (-.245,.465):
        rod((-1.11,1.4,z),(-.96,1.4,z),.02,ink)
    part('Cockpit')
    # Each needle starts at twelve o'clock and rotates around the local viewing axis.
    rod((0,0,-.019),(0,0,.079),.0035,amber,8)
    part('Needle')

    for i in range(64):
        a,b = tau*i/64,tau*(i+1)/64
        rod((.231*cos(a),.231*sin(a),0),(.231*cos(b),.231*sin(b),0),.021,
            gold if i in (15,16) else rubber,12)
    for a in (0,pi,1.5*pi):
        rod((0,0,0),(.227*cos(a),.227*sin(a),0),.019,seat)
    rod((0,0,-.04),(0,0,.04),.09,rubber,32)
    part('Rim')


def street():
    for name, fabric in [('Jade',teal),('Coral',cloth)]:
        # Leave the top edge inside the recessed storefront lintel.
        a,b,c,d = [Vector(p) for p in [(-2,-.92,-.345),(2,-.92,-.345),(2,.09,.02),(-2,.09,.02)]]
        extrude([a,b,c,d],Vector((0,0,-.032)),fabric,[(0,0),(1,0),(1,1),(0,1)])
        box((0,-.918,-.424),(4,.032,.163),fabric)
        box((0,-.923,-.516),(4,.042,.026),ivory)
        for x in (-1.84,1.84):
            rod((x,.19,-.79),(x,-.89,-.37),.026,alloy,6)
        part(name)
    # Box fan and sill brackets for first-floor shop walk-ups.
    box((0,-.224,0),(1.15,.436,.616),cement)
    box((0,-.453,0),(1.045,.027,.519),vent)
    disc(-.208,-.48,0,.247,ink,.031,16)
    for i in range(5):
        a = tau*i/5
        rod((-.208,-.503,0),(-.208+.182*cos(a),-.503,.182*sin(a)),.033,seat,5)
    for i in range(7):
        box((0,-.542,i*.075-.229),(1.045,.016,.016),alloy)
    for x in (-.406,.406):
        box((x,-.242,-.344),(.068,.55,.07),rubber)
    part('Condenser')

    # Existing bilingual stop name and poster remain independent of the metalwork.
    panel((0,-1.297,2.5),6.69,.035,.346,.051,wine)
    box((0,-1.304,2.322),(6.67,.023,.036),gold)
    for x in (-3,3):
        box((x,.649,.156),(.242,.244,.296),rubber)
        for z in (.288,1.188,2.377):
            box((x,.65,z),(.175,.172,.095),alloy)
        rod((x,.661,1.984),(x,-.801,2.577),.047,alloy)
        box((x,.565,1.32),(.124,.019,.127),gold)
    for x in (-2.9,-1.05,.85,2.775):
        box((x,.755,1.397),(.051,.078,2.215),alloy)
    for x in (-2.1,0,2.1):
        box((x,-.408,2.52),(1.892,.209,.087),rubber)
        box((x,-.408,2.47),(1.749,.141,.026),ice)
    for i in range(10):
        x = -1.565+.347*i
        box((x,.34,.588),(.329,.49,.031),signal)
        for y in (.147,.526):
            disc(x,y,.59,.013,alloy)
    for x in (-1.73,0,1.73):
        for y in (.149,.524):
            rod((x,y,.544),(x,y,.798),.024,alloy)
        rod((x,.149,.798),(x,.524,.798),.026,alloy)
    panel((-2.226,.656,1.482),.95,.129,1.42,.038,ink)
    box((-2.226,.579,1.482),(.872,.034,1.326),paper)
    for z in (.24,.383,2.624):
        rod((-4,-.2,z),(-4,-.2,z+.105),.068,ivory)
    part('Shelter')


def civil():
    # One repeat of the tunnel lighting trunk, wall dado and tiled service curb.
    # The two wall units are mirrored by rotating around the vertical axis.
    for z,depth,height,finish in [(.414,.174,.251,tile),(.611,.092,.15,signal),
                                   (.721,.063,.045,gold),(3.918,.136,.104,alloy),
                                   (4.097,.158,.084,rubber),(5.201,.274,.176,seat)]:
        box((depth*.5-.01,0,z),(depth,1,height),finish)
    part('WallRun')
    box((.175,0,4.851),(.31,2.83,.221),rubber)
    box((.342,0,4.851),(.055,2.585,.124),ice)
    box((.187,0,4.731),(.244,2.58,.038),ice)
    for y in (-1.321,1.321):
        box((.114,y,4.571),(.24,.11,1.3),alloy)
    box((.115,0,.955),(.198,.52,.295),ink)
    box((.219,0,.947),(.036,.297,.129),amber)
    part('WallLight')
    box((.194,0,1.87),(.348,1.05,1.781),alloy)
    box((.376,0,1.87),(.041,.926,1.682),wine)
    box((.408,0,2.197),(.043,.681,.634),vent)
    box((.414,0,1.467),(.042,.68,.093),ivory)
    part('ServiceBox')
    box((0,0,5.499),(9.1,.32,.168),seat)
    for x in (-2.34,2.34):
        box((x,0,5.419),(1.79,.46,.163),ink)
        box((x,0,5.323),(1.57,.293,.045),ice)
    part('CrossBeam')

    box((0,-.596,2.81),(.696,.144,5.62),cement)
    box((0,-.694,1.337),(.539,.104,2.619),ink)
    box((0,-.763,1.33),(.474,.045,2.48),hazard)
    for x in (-.225,0,.225):
        box((x,-.707,4.13),(.133,.117,2.813),alloy)
    for z in (2.876,5.219):
        box((0,-.776,z),(.53,.183,.213),rubber)
        box((0,-.882,z),(.416,.065,.106),amber)
    box((0,-.165,5.733),(.831,1.391,.206),cement)
    part('PortalPier')
    # Normalised width expansion joint and low profile deck marker with inset reflector.
    box((0,0,.043),(1,.187,.01),rubber)
    for y in (-.075,.075):
        box((0,y,.049),(1,.028,.009),alloy)
    part('DeckJoint')
    box((0,0,.043),(.322,.878,.016),alloy)
    box((0,0,.052),(.266,.823,.006),ink)
    for i in range(12):
        box((0,-.372+.068*i,.056),(.273,.027,.009),seat)
    part('DeckDrain')
    box((0,0,.063),(.165,.276,.062),seat)
    for y in (-.139,.139):
        box((0,y,.065),(.127,.018,.045),gold)
    part('RoadStud')


def concrete():
    # Tileable, cast-in-place panels with form-tie plugs. Project in world metres in Godot.
    size = 512
    v, u = np.mgrid[:size, :size]/size
    rng = np.random.default_rng(561)
    gray = rng.normal(178,10,(size,size))
    for i in (3,9,32,87):
        gray += 2*sin_wave(i*u+sin_wave(v*3)*.044)*sin_wave(2*v+i*.8)
        gray += 1.8*sin_wave(i*v+sin_wave(u*3)*.05)
    gray += rng.normal(0,6,(1,size))*(.5+.5*np.cos(v*4*pi))
    gray -= 37*((u < .007) | (v % .5 < .008))
    gray += 11*((u > .99) | (v % .5 > .49))
    hole = np.hypot(abs(u % .5-.25)-.124,abs(v % .5-.25)-.127)
    gray -= 46*(hole < .013)
    gray += 15*(hole < .008)
    pixels = np.ones((size,size,4),dtype='f')
    pixels[:,:,:3] = np.clip(gray[:,:,None]*np.array([1,.996,.955])/255,0,1)
    img = bpy.data.images.new('Formwork',width=size,height=size,alpha=False)
    img.pixels.foreach_set(pixels.ravel())
    img.filepath_raw = str(root/'Assets/Textures/detail-concrete.png')
    img.file_format = 'PNG'
    img.save()


def arrange_source():
    """Lay out working assemblies only after the pivot-preserving game export."""
    items = {obj.name: obj for obj in scene.objects}

    def place(name, at, rotation=(0,0,0), copy=False):
        obj = items[name]
        if copy:
            obj = obj.copy()
            scene.collection.objects.link(obj)
        obj.location, obj.rotation_euler = at, rotation
        return obj

    for asset, x in [('bus',0),('shelter',6)]:
        bpy.ops.import_scene.gltf(filepath=str(root/f'Assets/Models/{asset}.glb'))
        for obj in bpy.context.selected_objects:
            if obj.name.startswith('bus_Body'):
                for mat in obj.data.materials:
                    if mat.name.startswith('Antila_blue smoked glazing'):
                        mat.node_tree.nodes['Principled BSDF'].inputs['Alpha'].default_value=.14
                        mat.surface_render_method='BLENDED'
            if not obj.parent:
                obj.location.x += x
    for side in (-1,1):
        for y in (3,-2.5,-3.85):
            place('Hub',(side*1.369,y,.55),(0,0,pi if side<0 else 0),side<0 or y!=3)
    for y in (4.2,.45):
        for offset in (-.28,.28):
            place('DoorTrim',(-1.31,y+offset,1.36),copy=y!=4.2 or offset>0)
    place('Shelter',(6,0,0))
    place('Cockpit',(6,-4,1.7))
    place('Needle',(6-.288,-4+.819,1.7-.318),(0,radians(-125),0))
    place('Needle',(6+.288,-4+.819,1.7-.318),copy=True)
    place('Rim',(6,-4+.478,1.7-.539),(radians(62),0,0))
    for i,name in enumerate(('Jade','Coral')):
        place(name,(4+4.5*i,5,3.3))
        place('Condenser',(5+4.5*i,5,4.16),copy=i>0)
    place('CrossBeam',(-8,0,0))
    for sign in (-1,1):
        place('PortalPier',(-8+sign*4.9,-3,0),copy=sign>0)
        for name in ('WallRun','WallLight'):
            obj = place(name,(-8+sign*4.55,0,0),(0,0,pi if sign>0 else 0),sign>0)
            if name=='WallRun':
                obj.scale.y = 6
    place('ServiceBox',(-12.55,1.94,0))
    place('DeckJoint',(-8,-2,0)).scale.x = 7.4
    place('DeckDrain',(-11.61,-1,0))
    place('RoadStud',(-11.61,-2,0))
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.update()


previous = bpy.context.window.scene
scene = bpy.data.scenes.new('Transit fittings')
try:
    bpy.context.window.scene = scene
    vertices, faces, coords, surfaces = [], [], [], []
    materials = finishes()
    coach()
    saloon()
    cockpit()
    street()
    civil()
    concrete()
    bpy.context.view_layer.update()
    result = bpy.ops.export_scene.gltf(filepath=str(root/'Assets/Models/detail-kit.glb'),
        export_format='GLB', use_selection=True, use_active_scene=True, export_yup=True,
        export_apply=True, export_animations=False, export_cameras=False, export_lights=False)
    assert 'FINISHED' in result
    print('ANTILA_DETAIL_KIT_OK', len(scene.objects), 'parts')
    arrange_source()
    bpy.data.libraries.write(str(root/'Art/detail-kit.blend'), {scene}, compress=True)
finally:
    bpy.context.window.scene = previous
