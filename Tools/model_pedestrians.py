"""Original Antila commuters. Run through Blender MCP with ROOT set to the project.
Metres, feet on Z=0, looking towards -Y (+Z in Godot). No scan dependencies.
"""
from pathlib import Path
from math import pi, cos, sin, sqrt
import bpy
import numpy as np
from mathutils import Vector

root = Path(ROOT)
tau = pi*2
# Seeded woven clothing, skin, hair and accessories. One material per commuter.
swatches = (
    'e5a576 c98a62 b57550 92573c eebf91 c88766 bc7857 eab189 '
    '211c22 393031 564139 252632 555455 332329 bfc2ba 24242d '
    'bf4834 207974 e4ad47 24476c 547c94 825060 f0e5cd 668573 '
    '1c2939 364656 366882 655144 324f5a b39c7f 26333a 42485a '
    '161d27 f7efd9 ca8b3f 975032 bfcdd0 0c1522 843437 513428 '
    '3d8581 e2dbc6 2c537c 803442 2a4f51 605366 696945 1f3750'
).split()
black, white, brass, leather, steel, pupil, lips, brown = range(32,40)


def wardrobe():
    size=128
    pixels=np.ones((size*8,size*8,4),dtype='f')
    rng=np.random.default_rng(342)
    y,x=np.mgrid[:size,:size]/size
    for i,code in enumerate(swatches):
        base=np.array(list(bytes.fromhex(code)))
        change=rng.normal(0,1.5 if i<8 else 4,x.shape)
        if 8<=i<16:
            change+=6*np.sin(99*x+y*4)
        if 16<=i<32 or i>=40:
            change+=4*np.sin(225*x+111*y)+4*np.sin(117*x-237*y)
            change-=16*(1-y)**3+10*(y>.9)
        if i>=40:
            change+=np.where(y*10%1<.16,44,-3)
        if i in (42,43,46):
            change+=np.where(x*12%1<.2,33,-6)
        row,col=divmod(i,8)
        pixels[row*size:(row+1)*size,col*size:(col+1)*size,:3]=np.clip(base+change[...,None],0,255)/255
    img=bpy.data.images.new('Kowloon clothing',width=1024,height=1024,alpha=False)
    img.pixels.foreach_set(pixels.ravel())
    img.pack()
    mat=bpy.data.materials.new('Woven cotton and city wear')
    mat.use_nodes=True
    tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image=img
    tex.location=(-420,300)
    bsdf=mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Roughness'].default_value=.79
    mat.node_tree.links.new(tex.outputs['Color'],bsdf.inputs['Base Color'])
    return mat


class Figure:
    def __init__(self):
        self.v=[]
        self.f=[]
        self.uv=[]

    def surface(self, rings, color):
        # Shared vertices smooth the silhouette. Split UVs only on the inside seam.
        n=len(rings[0])
        start=len(self.v)
        for ring in rings:
            self.v.extend(ring)
        if self is not base:
            return
        row,col=divmod(color,8)

        def face(indices,uv):
            self.f.append(indices)
            self.uv.extend([((col+.06+.88*u)/8,(row+.06+.88*v)/8) for u,v in uv])

        for j in range(len(rings)-1):
            a=start+n*j
            for k in range(n):
                b,c=a+k,a+(k+1)%n
                u,w=k/n,(k+1)/n
                v,t=j/(len(rings)-1),(j+1)/(len(rings)-1)
                face((b,c,c+n,b+n),[(u,v),(w,v),(w,t),(u,t)])
        for i,sign in ((start,-1),(start+n*(len(rings)-1),1)):
            face([i+k for k in range(n)][::sign],[(.5+.4*cos(tau*k/n),.5+.4*sin(tau*k/n)) for k in range(n)][::sign])

    def loft(self, layers, color, n=12):
        self.surface([[(x+rx*cos(tau*k/n),y+ry*sin(tau*k/n),z) for k in range(n)]
                      for x,y,z,rx,ry in layers], color)

    def oval(self, center, radii, color, n=10):
        x,y,z=center
        rx,ry,rz=radii
        self.loft([(x,y,z+rz*sin(a),rx*cos(a),ry*cos(a))
                   for a in (-1.47,-.90,-.42,0,.42,.90,1.47)],color,n)

    def sleeve(self, a,b,r,s,color,n=8):
        # Stable local axes across all poses, including the midpoint of a step.
        a,b=Vector(a),Vector(b)
        d=(b-a).normalized()
        u=Vector((0,1,0)) if abs(d.x)>.94 else Vector((1,0,0))
        v=d.cross(u).normalized()
        u=v.cross(d)
        self.surface([[tuple(p+w*(u*cos(k*tau/n)+v*sin(k*tau/n))) for k in range(n)]
                      for p,w in ((a,r),(b,s))],color)

    def satchel(self, position, w,d,h,color):
        x,y,z=position
        self.loft([(x,y,z+h*i,w*r,d*r) for i,r in ((-.51,.65),(-.45,.98),(.36,1),(.49,.8),(.51,.53))],color,10)

    def limb(self, joints, color):
        # A continuous tube through the joint avoids an exposed seam as the knee bends.
        rings=[]
        for j,(p,r) in enumerate(joints):
            tangent=joints[min(j+1,len(joints)-1)][0]-joints[max(0,j-1)][0]
            v=tangent.cross(Vector((1,0,0))).normalized()
            u=v.cross(tangent).normalized()
            rings.append([tuple(p+r*(u*cos(k*tau/10)+v*sin(k*tau/10))) for k in range(10)])
        self.surface(rings,color)


def portrait(m,i,b,skin,hair,driver):
    # Cheekbones, tapered jaw, brow line and temples.
    m.loft([(0,.009,b+h,w,d) for h,w,d in (
        (.47,.05,.045),(.57,.048,.045),(.67,.053,.048))],skin)
    m.loft([(0,y,b+h,w,d) for h,y,w,d in (
        (.565,-.039,.037,.048),(.590,-.022,.069,.073),(.629,-.012,.085,.087),
        (.676,-.002,.094,.099),(.719,.002,.093,.103),(.755,.006,.089,.099),
        (.788,.012,.068,.073),(.81,.018,.022,.04))],skin,16)
    m.loft([(0,-.102,b+z,w,d) for z,w,d in (
        (.626,.011,.008),(.636,.018,.019),(.655,.011,.015),(.689,.006,.003))],skin,8)
    for s in (-1,1):
        m.oval((s*.092,.001,b+.656),(.013,.019,.031),skin,8)
        m.oval((s*.037,-.094,b+.671),(.015,.005,.007),white,8)
        m.oval((s*.036,-.098,b+.671),(.006,.003,.0065),pupil,8)
        m.sleeve((s*.017,-.099,b+.697),(s*.056,-.086,b+.696),.004,.003,hair,6)
        if i in (1,4,6):
            for k in range(10):
                def rim(t):
                    return (s*.038+.03*cos(t*tau/10),-.104,b+.671+.021*sin(t*tau/10))
                m.sleeve(rim(k),rim(k+1),.0022,.0022,black,5)
            m.sleeve((s*.066,-.101,b+.676),(s*.093,0,b+.675),.0025,.002,black,5)
        if i in (0,2,5):
            m.oval((s*.099,-.003,b+.63),(.005,.007,.009),brass,6)
    if i in (1,4,6):
        m.sleeve((-.009,-.105,b+.674),(.009,-.105,b+.674),.002,.002,black,5)
    for s in (-1,1):
        m.sleeve((0,-.101,b+.605),(s*.021,-.098,b+.609),.003,.002,lips,6)
    m.oval((0,.019,b+.749),(.103,.113,.082),hair,14)
    m.oval((0,.077,b+.69),(.087,.053,.099),hair)
    for s in (-1,1):
        m.oval((s*.084,.013,b+.716),(.018,.056,.047),hair,8)
        m.oval((s*.047,-.067,b+.75+s*.014),(.054,.039,.036),hair,10)
    if i in (0,5):
        m.oval((0,.096,b+.797),(.063,.064,.065),hair)
        if i==5:
            m.oval((0,.134,b+.642),(.042,.055,.154),hair)
    if i in (2,4):
        m.oval((0,.086,b+.62),(.106,.069,.146),hair)
        for s in (-1,1):
            m.oval((s*.09,.004,b+.634),(.025,.065,.119),hair)
    if i==3 or driver:
        color=24 if driver else 16
        m.oval((0,.006,b+.779),(.108,.123,.069),color,14)
        m.oval((0,-.105,b+.747),(.104,.082,.012),color,12)
        m.sleeve((0,-.117,b+.77),(0,-.124,b+.77),.015,.015,brass)
    if i==7:
        for s in (-1,1):
            m.oval((s*.103,0,b+.659),(.027,.038,.049),black)
            m.oval((s*.127,0,b+.659),(.006,.024,.029),brass)
            m.sleeve((s*.108,0,b+.67),(s*.092,0,b+.784),.011,.012,black)
        m.oval((0,.004,b+.79),(.109,.02,.055),black)


# X advances 20 cm per sample from -1.90 m on the kerb side to -0.10 in the aisle.
# Each row gives root height and the two sole centres (X, height), in bus metres.
# Hold one shoe on a tread while the other knee comes up over the next riser.
steps = [
    (.02, (-1.80,.02), (-1.94,.02)),
    (.00, (-1.61,.02), (-1.74,.24)),
    (.00, (-1.61,.02), (-1.48,.45)),
    (.00, (-1.61,.02), (-1.12,.37)),
    (.27, (-1.38,.56), (-1.12,.37)),
    (.32, (-.80,.52),  (-1.12,.37)),
    (.45, (-.80,.52),  (-.94,.71)),
    (.46, (-.80,.52),  (-.48,.67)),
    (.61, (-.43,.76),  (-.48,.67)),
    (.66, (-.02,.66),  (-.15,.66)),
]


def outfit(m,i,phase=None,seated=False,driver=False,tread=None,entering=True):
    # The same topology supplies the relaxed pose and eight samples of the gait.
    skin=i
    hair=(8,9,8,11,10,13,14,9)[i]
    shirt=(16,22,40,19,45,18,21,42)[i]
    trousers=(24,25,27,26,24,26,29,30)[i]
    if driver:
        shirt,trousers=20,24
    slim=i in (0,2,4,5)
    w=.151 if slim else .176
    a=0 if phase is None else tau*phase
    b=.085 if seated else (.948 if phase is None else .913-.021*cos(2*a))
    sway=0 if seated else (.024*(-1)**i if phase is None else .019*sin(a))
    # Two-link legs with a constant speed planted foot and a raised swing foot.
    for s in (-1,1):
        x=s*.088
        p=((phase or 0)+(.5 if s>0 else 0))%1
        if seated:
            knee=Vector((x,-.407,b-.01))
            ankle=Vector((x,-.44,b-.424))
        else:
            forward=.052*s if phase is None else (.31-1.24*p if p<=.5 else -.31*cos(tau*(p-.5)))
            lift=.128*sin(tau*(p-.5)) if p>.5 else 0
            if tread is not None:
                root,left,right=steps[tread]
                target,height=left if s<0 else right
                forward=(target-(-1.9+tread*.2))*(1 if entering else -1)/.925-.06
                lift=(height-root)/.925
            ankle=Vector((x,-forward,.094+lift))
            hip=Vector((x,0,b))
            axis=ankle-hip
            knee=(hip+ankle)/2+Vector((0,axis.z,-axis.y)).normalized()*sqrt(max(0,.433**2-axis.length_squared/4))
        hip=Vector((x,0,b))
        hem=ankle.lerp(knee,.13)
        # Taper the upper thigh inside the shirt even at the peak of a swing.
        m.limb([(hip,.063),(hip.lerp(knee,.26),.083),(hip.lerp(knee,.65),.082),(knee.lerp(hip,.12),.071),
                (knee,.07),(knee.lerp(hem,.2),.065),(knee.lerp(hem,.35),.068),
                (hem.lerp(knee,.08),.052),(hem,.056)],trousers)
        m.sleeve(hem,ankle,.047,.039,white if slim else black)
        shoe=white if i in (0,2,3,7) else brown if i in (1,6) else black
        m.loft([(x,ankle.y+dy,ankle.z+z,rx,ry) for dy,z,rx,ry in (
            (-.055,-.086,.057,.132),(-.061,-.042,.061,.133),(-.031,-.019,.058,.097),
            (0,.033,.045,.061))],shoe)
        m.loft([(x,ankle.y-.06,ankle.z+z,.063,.138) for z in (-.094,-.073)],black if shoe==white else white)
        for j in range(3):
            y,z=ankle.y-.115+j*.018,ankle.z-.034+j*.009
            m.sleeve((x-.037,y,z),(x+.037,y,z),.003,.003,steel,5)
    m.oval((0,.003,b-.014),(.178,.113,.104),trousers,12)
    m.loft([(0,0,b+h,rx,ry) for h,rx,ry in (
        (-.032,w+.041,.149),(.01,w+.036,.135),(.145,w-.008,.102),(.276,w+.004,.122),
        (.363,w+.013,.122),(.442,w+.02,.104),(.478,w-.018,.091),(.502,.061,.059))],shirt,16)
    m.loft([(0,0,b+h,r,r*.87) for h,r in ((.46,.113),(.49,.089),(.51,.071))],24 if i==7 else shirt)
    if i in (1,3,4,6) or driver:
        m.sleeve((0,-.121,b+.026),(0,-.123,b+.435),.005,.005,white)
        for j in range(5):
            m.oval((0,-.129,b+.08+.07*j),(.005,.004,.005),brass,6)
        for s in (-1,1):
            m.sleeve((s*.061,-.052,b+.497),(s*.031,-.121,b+.414),.035,.009,white)
        if driver or i==1:
            m.sleeve((0,-.125,b+.43),(0,-.123,b+.151),.013,.025,24)
    if driver or i in (0,5):
        m.satchel((.09,-.115,b+.334),.048,.009,.044,white)
        m.satchel((.09,-.123,b+.337),.035,.006,.009,19)
    if i in (0,2,6):
        path=[(.138,.036,b+.452),(.119,-.072,b+.455),(.045,-.126,b+.352),
              (-.063,-.126,b+.223),(-.177,-.129,b+.069)]
        for first,last in zip(path,path[1:]):
            m.sleeve(first,last,.016,.016,brown)
        m.satchel((-.173,-.098,b+.028),.103,.068,.173,leather)
        m.satchel((-.173,-.121,b+.06),.111,.059,.083,brown)
        m.oval((-.173,-.183,b+.043),(.012,.005,.013),brass,6)
    if not seated and i in (3,5,7):
        m.satchel((0,.165,b+.251),.17,.096,.389,30)
        m.satchel((0,.242,b+.186),.132,.045,.161,34 if i==5 else 20)
        for s in (-1,1):
            m.sleeve((s*.121,.109,b+.414),(s*.124,-.052,b+.476),.029,.022,30)
            m.sleeve((s*.124,-.052,b+.476),(s*.135,-.109,b+.125),.022,.019,30)
    for s in (-1,1):
        phone=(i in (1,5) and s==1 and not seated)
        swing=0 if phase is None else -s*cos(a)
        shoulder=Vector((s*(w+.014),-.006,b+.413))
        elbow=Vector((s*(w+.056),.037+.126*swing,b+.154+.031*abs(swing)))
        hand=Vector((s*(w+.072),-.044+.217*swing,b-.09+.045*abs(swing)))
        if phone:
            hand=Vector((.106,-.222,b+.293))
        if entering and tread in (5,6,7) and s==1:
            # Reach to the side-mounted fare reader before clearing the aisle.
            hand=Vector((.38,-.157+(tread-6)*.13,b+.17))
            elbow=Vector((.309,.086,b+.168))
        if seated:
            elbow=Vector((s*.21,-.09,b+.183))
            hand=Vector((s*.196,-.348,b+.33) if driver else (s*.142,-.326,b+.107))
        cuff=shoulder.lerp(elbow,.64)
        m.limb([(shoulder+Vector((-s*.041,0,.05)),.025),
                (shoulder+Vector((-s*.015,0,.036)),.056),
                (shoulder,.068),(cuff,.062)],shirt)
        m.limb([(cuff.lerp(shoulder,.1),.05),(elbow.lerp(cuff,.25),.044),
                (elbow,.045),(elbow.lerp(hand,.29),.047),(hand,.026)],skin)
        m.oval(hand,(.032,.043,.052),skin,8)
        m.oval(hand+Vector((-s*.018,-.025,.012)),(.021,.024,.023),skin,6)
        if s==1:
            m.sleeve(hand.lerp(elbow,.17),hand.lerp(elbow,.25),.035,.036,black)
        if phone:
            m.satchel(hand+Vector((.003,-.016,.056)),.042,.012,.135,black)
            m.satchel(hand+Vector((.003,-.029,.088)),.018,.006,.02,steel)
    portrait(m,i,b,skin,hair,driver)
    if sway:
        m.v=[(x+sway*min(1,max(0,(z-.18)/.75)),y,z) for x,y,z in m.v]


def link(name,mesh):
    obj=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(obj)
    obj.select_set(True)
    return obj


def build(i, seated=False, driver=False):
    global base
    base=Figure()
    outfit(base,i,seated=seated,driver=driver)
    name='Driver' if driver else ('Rider' if seated else 'Resident')+str(i)
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(base.v,[],base.f)
    assert not mesh.validate(), name
    mesh.polygons.foreach_set('use_smooth',[True]*len(base.f))
    mesh.uv_layers.new().data.foreach_set('uv',np.array(base.uv,dtype='f').ravel())
    mesh.materials.append(mat)
    link(name,mesh)
    if seated:
        return
    # Keep the standing version free of per-instance blend buffers.
    walk=link('Walker'+str(i),mesh.copy())
    walk.data.name=walk.name
    walk.shape_key_add(name='Basis')
    def add_pose(name,**params):
        pose=Figure()
        outfit(pose,i,**params)
        assert len(pose.v)==len(base.v)
        key=walk.shape_key_add(name=name,from_mix=False)
        key.data.foreach_set('co',np.array(pose.v,dtype='f').ravel())
    for step in range(8):
        add_pose('Step'+str(step),phase=step/8)
    for direction in ('Enter','Exit'):
        for t in range(len(steps)):
            add_pose(direction+str(t),tread=t,entering=direction=='Enter')


previous=bpy.context.window.scene
scene=bpy.data.scenes.new('Street and carriage')
try:
    bpy.context.window.scene=scene
    mat=wardrobe()
    for index in range(8):
        build(index)
    for index in range(8):
        build(index,seated=True)
    build(1,seated=True,driver=True)
    bpy.context.view_layer.update()
    result=bpy.ops.export_scene.gltf(filepath=str(root/'Assets/Models/city-people.glb'),
        export_format='GLB',use_selection=True,use_active_scene=True,export_yup=True,export_apply=False,
        export_morph=True,export_morph_normal=True,export_try_sparse_sk=True,export_animations=False,export_cameras=False,export_lights=False)
    assert 'FINISHED' in result
    for obj in scene.objects:
        row=1 if obj.name.startswith('Walker') else (0 if obj.name.startswith('Resident') else 2)
        index=4 if obj.name=='Driver' else int(obj.name[-1])
        obj.location=(index-3.5,1.7*row,.84 if row==2 else 0)
        if row==1:
            obj.data.shape_keys.key_blocks['Step'+str(index)].value=1
        obj.select_set(False)
    bpy.context.view_layer.update()
    bpy.data.libraries.write(str(root/'Art/city-people.blend'),{scene},compress=True)
    print('ANTILA_PEOPLE_OK',len(scene.objects),'figures, eight walk cycles')
finally:
    bpy.context.window.scene=previous
