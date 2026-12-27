"""Map room. Blender -b --factory-startup -P art/source/rooms/build_map_room.py
Add -- --terrace to write the dining roof as well, which the game does not use while its door is locked."""
import math
from pathlib import Path
import random
import re
import sys

import bpy
from mathutils import Vector as V, geometry

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "exterior")]
sys.dont_write_bytecode = True

import villa_kit as K
import villa_layout as L
import exterior_layout as E
from build_service_wing import ServiceRoom, OWN_LAYER as MASK, LAMP_GLASS, LAMP_GLASS_RESOURCE
from build_games import glb_data, triangles, millwork, ring, pin, PUZZLE
from library_fittings import band

BAY = L.room("bedrooms_east")
ENTRY, EXIT = [next(d for d in L.doors_of("upper_east") if d.key == k)
               for k in ("corridor_guest_2", "upper_east_door")]
WIN = next(o for o in E.OPENINGS if o.key == "guest_s2")
ROOF = next(a for a in E.MASSES if a.key == "dining")
F, H = BAY.z, BAY.height
X, S, N = ENTRY.at[0], BAY.rect[1], BAY.rect[3]
RECT = (11.30, S, 14.20, N)
TERRACE = "--terrace" in sys.argv
T = F + .83
Z, U, Y = K.Z, V((1, 0, 0)), V((0, 1, 0))
W, D, B, I = "M_WoodWarm", "M_Wood", "M_Brass", "M_Bone"
BLUE, RED, G, PAPER = "M_PaintBlue", "M_Leather", "M_LeatherGreen", "M_MapBlank"
COPPER, GOLD, DARK = "M_Copper", "M_Gilt", "M_MarbleDark"
P = math.pi
UV = [(0, 0), (1, 0), (1, 1), (0, 1)]


def polar(a, r, u=U, v=Y):
    return r * (math.cos(a)*u + math.sin(a)*v)


def flat(m, x0, y0, x1, y1, z, mat, facing=Z, uv=None):
    m.face([(x0,y0,z), (x1,y0,z), (x1,y1,z), (x0,y1,z)], mat, facing=facing, uvs=uv)


def mark(m, c, u, v, r, mat, n=8):
    m.face([c+polar(i*P/n, r*(.46 if i%2 else 1), u, v) for i in range(n*2)],
           mat, facing=u.cross(v))


def placeholder(room, name, pos, normal, needs):
    room.marker("Placeholders", "Placeholder_map_room_"+name, pos, normal, needs=needs)


def terrace():
    # A separate instance: the gate can omit this whole model including collision.
    assert (EXIT.at, EXIT.width, EXIT.height) == ((X,10),1.1,2.3)
    a = ROOF
    assert (a.x0,a.y0,a.x1,a.y1,a.deck,a.top) == (7,10.2,16.9,14.3,5.35,5.7)
    r = K.Room("map_terrace", "MapTerrace")
    m = K.Mesh("Dining_Deck")
    flat(m,a.x0,a.y0,a.x1,a.y1,a.deck,"M_StoneFlag")
    r.solid((7,10.2,5.21),(16.9,14.3,5.35))
    # Corridor owns 9.80..9.93. Landing to the hinge, then a 1:4 fall.
    flat(m,12.2,9.93,13.3,10,F,"M_MarbleWhite")
    r.solid((12.2,9.93,5.24),(13.3,10,F))
    m.face([(12.2,10,F),(13.3,10,F),(13.3,10.2,a.deck),(12.2,10.2,a.deck)],"M_StoneTread",facing=Z)
    r.ramp(12.2,13.3,10,10.2,F,a.deck,thick=.14)
    for l,b,h,t in [(7,10.2,7.13,14.3),(16.60,10.2,16.9,14.3),(7.13,14,16.6,14.3),
                    (7.13,10.2,12.2,10.26),(13.3,10.2,16.6,10.26)]:
        r.solid((l,b,5.34),(h,t,6.85))
    # Exterior north wall seen on the way back. Mate to the host's 13 cm reveals.
    w = K.Wall((7,10.2),(1,0),(0,1),12,F)
    holes = []
    for e in E.OPENINGS:
        if e.room=="upper_east" and e.face=="N":
            o = K.Opening(e.at-7,e.width/2,e.sill-F,e.spring-F,.27,e.head)
            assert e.plane==10.2 and abs(o.apex()+F-e.apex)<1e-4
            if e.key=="upper_east_door":
                assert (e.at,e.width,e.sill,e.spring)==(X,EXIT.width,F,round(F+EXIT.height,3))
            holes.append(o)
            K.architrave(m,w,o,.115,.045,"M_Plaster")
    assert len(holes)==3
    K.build_wall(m,w,0,4.1,holes,"M_Limewash","M_Plaster")
    for x0,x1 in [(7,12.2),(13.3,19)]:
        m.box((x0,10.11,5.33),(x1,10.245,5.56),"M_StoneTread",skip=("-y",))
    m.box((7,10.16,8.75),(19,10.38,8.92),"M_Plaster",skip=("-y",))
    # East face of the hall closes the west side of this roof.
    m.face([(7,10.2,5.35),(7,18.5,5.35),(7,18.5,9.4),(7,10.2,9.4)],"M_Ablaq",facing=U)
    for z in (5.53,8.78):
        m.box((6.98,10.201,z),(7.113,18.5,z+.13),"M_StoneTread",skip=("-x",))
    for y in (11.07,13.36,15.65,17.94):
        m.box((6.95,y-.17,5.34),(7.073,y+.17,9.39),"M_Limewash",skip=("-x",))
    # Low coping, matching house_parts.railing with one shared corner post.
    for l,b,h,t in [(16.62,10.25,16.88,14),(7.01,14,16.88,14.29)]:
        m.box((l,b,5.32),(h,t,5.66),"M_Limewash",skip=("-z","+z"))
        m.box((l-.009,b,5.659),(h+.009,t,5.70),"M_StoneTread",skip=("-z",))
    for j,(p,q) in enumerate([((16.75,10.25),(16.75,14.15)),((16.75,14.15),(7.05,14.15))]):
        p,q = V((*p,5.7)),V((*q,5.7))
        d = (q-p).normalized()
        for h,width,depth in [(.62,.045,.018),(.10,.012,.03),(.48,.012,.03)]:
            m.sweep([p+Z*h+d*j*width/2,q+Z*h+d*(1-j)*width/2],width,depth,"M_Iron",up=Z)
        n = round((q-p).length/.14)
        for i in range(j,n+1):
            c = p.lerp(q,i/n)
            m.cylinder(c,c+Z*.615,.016 if i in (0,n) or i%14==0 else .0075,"M_Iron",4,caps=False)
    m.finish()
    r.col.finish()
    path = Path(K.GLB_DIR)/"map_terrace.glb"
    bpy.ops.export_scene.gltf(filepath=str(path),export_format="GLB",export_image_format="NONE",
                              export_cameras=False,export_lights=False,export_apply=True,export_yup=True)
    r.write_import(str(path),sorted(set(K.MATS)-{"M_Collision"}))


def contours(room):
    """Three islands with real bores. A broken inlay joins when seated broad to narrow."""
    m = K.Mesh("Chart_Register")
    c = V((X,1.035,T+.023))
    m.chamfer_box((12.36,.75,T+.002),(13.14,1.32,c.z),W,.006)
    flat(m,12.37,.76,13.13,1.31,c.z+.001,PAPER,uv=UV)
    for s in (-1,1):
        x = X+s*.064
        m.lathe([(.012,0),(.009,.012),(.009,.099),(.006,.108)],(x,c.y,c.z),B,16,cap_top=True)
        ring(m,x,c.y,c.z+.002,.013,.021)
    m.finish()
    order = []
    for i,(x,y,r,mat) in enumerate([(X,1.035,.231,G),(12.01,1.09,.176,"M_Clay"),(13.37,1.17,.127,I)]):
        z = c.z+.003 if not i else T+.004
        plate = K.Mesh(f"Map_Contour_{i+1}",(x,y,z))
        def shore(a):
            return polar(a,r*(1+.099*math.sin(3*a)+.045*math.cos(7*a)),U,.81*Y)
        outside = [V((x,y,z))+shore(P*j/32) for j in range(64)]
        loops = [outside]+[[V((x+s*.064,y,z))+polar(-P*j/8,.012) for j in range(16)] for s in (-1,1)]
        points = sum(loops,[])
        for tri in geometry.tessellate_polygon(loops):
            ps = [points[k] for k in tri]
            plate.face(ps,mat,facing=-Z)
            plate.face([p+.024*Z for p in ps],mat,facing=Z)
        for l in loops:
            for p,q in zip(l,l[1:]+l[:1]):
                plate.face([p,q,q+.024*Z,p+.024*Z],W if l is outside else B,facing=(q-p).cross(Z))
        plate.pipe([p+.0241*Z for p in outside+[outside[0]]],.0018,B,5)
        # The summit star and bearing are repeated on the wall chart.
        a = P/6+P
        top = V((x,y,z+.025))
        end = shore(math.atan2(math.sin(a)/.81,math.cos(a))).length
        plate.sweep([top+polar(a,.018),top+polar(a,end-.004)],.011,.0015,BLUE,up=Z)
        if i==2:
            mark(plate,top+Z*.001,U,Y,.026,RED)
        order.append(plate.finish())
    # Lift above both pins before translation. Verify the bore walls and final clearances.
    for i,ob in enumerate(order):
        reset = ob.location.copy()
        ob.location = c+Z*.13
        ob.location.z = c.z+.003+i*.026
        bpy.context.view_layer.update()
        for s in (-1,1):
            axis = c+s*.064*U
            radii = [(ob.matrix_world@v.co-axis).xy.length for v in ob.data.vertices]
            assert min(radii)>.009 and abs(min(radii)-.012)<.0001
        assert ob.location.z+.024<c.z+.099
        ob.location = reset
    room.spot("map_room_contours",c+.055*Z,(X,2.02),(X,1.68,F+1.66),floor=F)
    placeholder(room,"sheets",(12.44,.81,c.z+.005),Z,"Leave the chart legend blank.")


def shell(room):
    assert (F,H,S,N,ENTRY.at,ENTRY.width,ENTRY.height)==(5.4,3.4,.5,7.3,(12.75,7.55),.9,2.5)
    assert (WIN.at,WIN.plane,WIN.width,WIN.shutters)==(X,.1,1,"shut")
    sh,trim,top,glass = [K.Mesh("MapRoom_"+s) for s in ("Shell","Joinery","Ceiling","Window_Glass")]
    for side,w in K.room_walls(RECT,F).items():
        ops, gaps = [], []
        if side=="n":
            o = K.Opening(w.s_of(*ENTRY.at),ENTRY.width/2,0,ENTRY.height,.25)
            gaps.append((o.s-o.a,o.s+o.a,o.zs))
            ops.append(o)
        if side=="s":
            o = K.Opening(w.s_of(X,.1),WIN.width/2,WIN.sill-F,WIN.spring-F,.24,WIN.head)
            assert abs(o.apex()+F-WIN.apex)<.0001
            ops.append(o)
            glass.face([w.at(s,z,-.105) for s,z in o.outline()],"M_Glass",facing=w.n)
            trim.face([w.at(s,z,-.233) for s,z in o.outline()],"M_Void",facing=w.n)
            trim.face([w.at(s,z,-.17) for s,z in o.outline(zb=o.zs)],"M_Mashrabiya",facing=w.n)
            for j in range(2):
                l = X-.497+.5*j
                for x in (l,l+.437):
                    trim.box((x,.31,6.205),(x+.056,.365,7.846),D)
                for h in (6.21,6.982,7.75):
                    trim.box((l+.055,.315,h),(l+.439,.361,h+.092),W)
                for k in range(23):
                    z = 6.31+k*.063
                    if k==11:
                        continue
                    trim.prism([(l+.053,.31,z),(l+.44,.31,z),(l+.44,.357,z+.045),(l+.053,.357,z+.045)],Z,.009,D)
            trim.box((12.253,.37,7.814),(13.247,.517,7.868),W)
            for a in range(1,8):
                trim.cylinder((X,.38,7.85),V((X,.38,7.85))+polar(a*P/8,.493,U,Z),.011,W)
            trim.chamfer_box((12.17,.36,6.147),(13.33,.65,6.207),"M_MarbleWhite",.01)
        K.build_wall(sh,w,0,H,ops,"M_Damask",W)
        K.wall_collision(room,w,H,gaps)
        for hole in ops:
            K.architrave(trim,w,hole,.1,.04,W,zb=hole.zb)
        for l,r in K.spans_without(w,0,w.length,ops,pad=.101):
            millwork(trim,w,l,r,[(0,.055,W),(.16,.055,W),(.19,.03,W),(.88,.03,W),
                                 (.90,.062,W),(.94,.062,W),(.95,.04,B),(.95,0,W)])
            count = max(1,round((r-l)/.77))
            for j in range(count):
                K.raised_panel(trim,w,l+j*(r-l)/count+.07,l+(j+1)*(r-l)/count-.07,.25,.83,W)
        millwork(trim,w,0,w.length,[(3.06,0,W),(3.08,.035,B),(3.21,.035,"M_GiltFrieze"),
                                    (3.23,.055,B),(3.265,.065,"M_Plaster"),(3.32,.14,"M_Plaster"),
                                    (3.37,.14,"M_Plaster"),(H,.19,"M_Plaster")])
    flat(sh,*RECT,F,"M_Parquet")
    flat(sh,12.30,N,13.2,7.55,F,"M_MarbleWhite")
    flat(top,*RECT,F+H,"M_Plaster",-Z)
    room.solid((11.3,S,F-.16),(14.2,N,F))
    room.solid((12.3,N,F-.16),(13.2,7.55,F))
    for m in (sh,trim,top,glass):
        m.finish()


def pulls(m, c, u, n):
    for s in (-1,1):
        p = c+s*u*.052
        m.cylinder(p,p+n*.009,.018,B,12)
        m.cylinder(p+n*.007,p+n*.038,.006,B,8)
    m.cylinder(c-u*.06+n*.035,c+u*.06+n*.035,.0085,B,10)


def furniture(room):
    m = K.Mesh("MapRoom_FlatFiles")
    m.chamfer_box((11.45,.67,T-.061),(14.05,1.435,T),W,.012)
    m.box((11.5,.72,T-.134),(14,1.397,T-.053),D)
    for x in (11.81,13.69):
        m.chamfer_box((x-.324,.736,F+.033),(x+.324,1.363,T-.118),W,.013)
        m.chamfer_box((x-.341,.713,F+.004),(x+.341,1.395,F+.091),D,.009)
        for j in range(4):
            h = F+.17+.148*j
            m.chamfer_box((x-.282,1.361,h-.067),(x+.282,1.387,h+.067),D,.005)
            pulls(m,V((x,1.387,h)),U,Y)
    room.solid((11.45,.67,F),(14.05,1.45,T))
    # Shallow plan chest below the hanging sheet. One short drawer left proud.
    m.chamfer_box((11.38,2.71,F+.051),(11.82,4.94,F+.84),D,.012)
    m.chamfer_box((11.37,2.674,F+.813),(11.88,4.981,F+.87),W,.01)
    m.chamfer_box((11.369,2.68,F+.003),(11.845,4.96,F+.105),W,.01)
    for j in range(6):
        h = F+.166+.117*j
        for k,y in enumerate((3.29,4.36)):
            x = 11.942 if (j,k)==(4,0) else 11.856
            m.chamfer_box((11.816,y-.522,h-.052),(x,y+.522,h+.052),W,.005)
            for t in (-.32,.32):
                pulls(m,V((x,y+t,h)),Y,U)
            m.box((x-.003,y-.068,h-.024),(x+.005,y+.068,h+.024),B)
            m.box((x+.004,y-.059,h-.015),(x+.006,y+.059,h+.015),I)
    placeholder(room,"files",(11.87,3.29,F+.75),U,"Blank drawer tickets for the map collection.")
    room.solid((11.37,2.67,F),(11.99,4.99,F+.87))
    # Kept at one end: spares, tired leather tubes and a few boards of different lengths.
    rng = random.Random(18)
    for x,y,z,horiz in [(11.61,3.63,F+.87,True),(13.81,6.66,F,False),(11.68,5.43,F,False)]:
        c = V((x,y,z))
        if not horiz:
            m.lathe([(.2,0),(.22,.059),(.23,.45),(.235,.552),(.218,.553),(.204,.12)],c,RED,20)
            for h in (.058,.485,.54):
                band(m,c+h*Z,.234 if h>.35 else .221,.021,.005,B,Z,20)
        for i in range(3 if horiz else 7):
            a = c+((i-1)*.118*U+.057*Z if horiz else polar(i*P/3,.135 if i<6 else 0)+.012*Z)
            axis = Y if horiz else Z
            b = a+axis*rng.uniform(.74,1.23)
            if horiz:
                a -= Y*.48
                b -= Y*.48
            else:
                b += (a-c).xy.to_3d()*rng.uniform(.1,.68)
            d = (b-a).normalized()
            m.cylinder(a,b,.05,[PAPER,W,"M_LinenAged",RED][i%4],16,False)
            m.cylinder(b,b-d*.04,.046,D,16)
            for t in (.31,.82,.986):
                band(m,a.lerp(b,t),.049,.023,.004,RED if t<.5 else B,d,16)
        if not horiz:
            room.solid((x-.235,y-.235,F),(x+.235,y+.235,F+.63))
    m.finish()
    room.slot("side_chair",(11.78,1.97,F+.004),front=(.28,-1))
    room.slot("damask_runner",(12.74,4.32,F+.002),scale=1.26)
    for x,y,z in [(13.81,.86,T+.002)]:
        room.slot("book_stack",(x,y,z),fwd=(.19,1,0),lamp=True)
    room.decal("decal_scuff.png",(X,1.93,F),Z,(1.45,.75),depth=.11,alpha=.72,up=(0,1,0))
    room.decal("decal_scuff.png",(X,6.86,F),Z,(1.04,.7),depth=.11,alpha=.58,up=(0,1,0))


def bearings(room):
    m = K.Mesh("MapRoom_Roller")
    c = V((11.494,3.83,F+1.71))
    def at(u,v,d=0):
        return c+Y*u+Z*v+U*d
    # The library's top roller and weighted bottom rail.
    m.chamfer_box(at(-1.112,-.682,-.138),at(1.112,.68,-.045),D,.015)
    m.chamfer_box(at(-1.166,.727,-.185),at(1.166,.79,.064),W,.01)
    for s in (-1,1):
        m.chamfer_box(at(s*1.115-.019,.54,-.17),at(s*1.115+.019,.733,.05),W,.006)
        m.cylinder(at(s*1.072,.654,-.036),at(s*1.192,.654,-.036),.026,B,12)
        m.cylinder(at(s*1.047,-.61,-.024),at(s*1.13,-.61,-.024),.018,B,12)
    m.cylinder(at(-1.083,.654,-.036),at(1.083,.654,-.036),.036,"M_LinenAged",20)
    m.face([at(-1.04,-.61),at(1.04,-.61),at(1.04,.654),at(-1.04,.654)],PAPER,facing=U,uvs=UV)
    m.chamfer_box(at(-1.077,-.635,-.043),at(1.077,-.586,.008),W,.004)
    m.pipe([at(.022*math.cos(i*P/8),-.654+.022*math.sin(i*P/8),-.012) for i in range(17)],.004,B)
    # Engraved river, its islands, then the baseline and a bearing rising to the right.
    for i in range(3):
        def course(t):
            h = t/64
            return at(.094*math.sin(h*11)+.128*math.sin(h*5)-.18+.013*i+
                      max(h-.61,0)*(i-1)*1.32,h*1.195-.572,.002)
        m.sweep([course(k) for k in range(65)],.009 if i!=1 else .016,.001,BLUE,up=U)
    for l,h,r in [(.37,.21362,.398),(-.71,-.22,.196),(-.65,.29,.144),(.785,-.341,.16)]:
        for k in range(1,7):
            pts = [at(l,h,.003)+polar(t*P/40,r*k/6*(1+.105*math.sin(t*P/8)+.059*math.cos(t*P/10)),Y,.68*Z)
                   for t in range(81)]
            for p,q in zip(pts,pts[1:]):
                if abs(q.y-c.y)<1 and abs(q.z-c.z)<.56:
                    m.face([p,q,q+.003*Z,p+.003*Z],RED,facing=U)
    for a,length in [(0,.89),(P/6,.97)]:
        d = polar(a,1,Y,Z)
        m.sweep([at(0,0,.005)-length*d,at(0,0,.005)+length*d],.006,.001,RED if a else D,up=U)
    target = (.37,.37*math.tan(P/6))
    for u,v in [(0,0),target]:
        mark(m,at(u,v,.007),Y,Z,.058,RED if u else BLUE)
        mark(m,at(u,v,.008),Y,Z,.032,GOLD)
    for s in (-1,1):
        for t in (-1,1):
            m.cylinder(at(s*.999,t*.616,-.022),at(s*.999,t*.616,.036),.013,B,12)
            m.cylinder(at(s*1.068,t*.56,-.024),at(s*1.068,t*.56,.064),.014,B,12)
        for j in range(-24,25):
            v = s*.565
            m.face([at(j*.04+du,v-s*dh,.006) for du,dh in [(-.002,0),(.002,0),(.002,.026 if j%3==0 else .013),(-.002,.012)]],D,facing=U)
    m.finish()
    # Twin blades leave the crossing in sight. Separate depths let both shoes clear.
    for i,(name,offset,end,d) in enumerate([("Column",-.74,.616,.017),("Level",-.33,1.068,.044)]):
        def rule(u,v,h):
            return at(offset+u,v,d+h) if not i else at(v,offset+u,d+h)
        blade = K.Mesh("Map_Rule_"+name,rule(0,0,0))
        for s in (-1,1):
            blade.chamfer_box(rule(s*.017-.008,-end,0),rule(s*.017+.008,end,.006),B,.0015)
            blade.chamfer_box(rule(-.046,s*end-.028,-.007),rule(.046,s*end+.028,.011),W,.004)
            blade.cylinder(rule(0,s*end,.009),rule(0,s*end,.025),.018,B,16)
            for j in range(1,20 if i else 11):
                blade.cylinder(rule(.01,j*s*.05,.0064),rule(.024,j*s*.05,.0064),.0015,D,4,False)
        ob = blade.finish()
        slide = Y if not i else Z
        assert abs(target[i]) < (.94 if not i else .50)
        assert abs((ob.location+slide*(target[i]-offset)-at(*target)).dot(slide))<.0001
    room.spot("map_room_bearings",c,(12.63,3.83),(12.95,3.83,F+1.69),floor=F)
    placeholder(room,"survey",at(.88,.45,.01),U,"No place names or title on the survey sheet.")


def ticks(m,c,u,v,r,n,span=P*2):
    for j in range(n+(span<2*P)):
        d = polar(span*j/n,1,u,v)
        t = d.cross(u.cross(v))*.0016
        p,q = c+d*r,c+d*(r-(.027 if j%6==0 else .013))
        m.face([p-t,p+t,q+t,q-t],D,facing=u.cross(v))


def dial(room):
    c = V((13.86,4.37,F+1.60))
    n,u = -U,-Y
    # East wall: screen right is south.

    m = K.Mesh("MapRoom_Meridian")
    for s in (-1,1):
        y = c.y+s*.635
        for k in (-1,1):
            m.lathe([(.046,.003),(.062,.051),(.041,.093),(.027,.43),(.049,.56),(.035,.61),(.04,.75)],
                    (c.x+k*.149,y,F),W,12)
        m.chamfer_box((13.817,y-.034,F+.806),(13.913,y+.034,c.z+.079),W,.007)
        m.cylinder(c+u*(s*.55),c+u*(s*.685),.025,B,12)
        m.cylinder(c+u*(s*.67),c+u*(s*.703),.044,B,16)
    m.chamfer_box((13.57,3.613,F+.731),(14.116,5.127,F+.816),D,.013)
    m.box((13.602,3.646,F+.672),(14.076,5.092,F+.738),W)
    room.solid((13.56,3.61,F),(14.12,5.13,F+2.18))
    for r,w,t,mat in [(.567,.072,.032,W),(.554,.077,.011,B),(.514,.066,.036,B),(.505,.055,.006,D)]:
        band(m,c,r,w,t,mat,n,80)
    ticks(m,c+n*.034,u,Z,.546,120)
    # The mask is a cut skyline anchored to the outer cradle. Three open sights pick out one asterism.

    goals = [(.407,30),(.315,76),(.378,142)]
    for radius,angle in goals:
        d = polar(math.radians(angle),1,u,Z)
        p = c+d*radius+n*.055
        band(m,p,.038,.013,.01,B,n,28)
        m.cylinder(p+d*.043,c+d*.573+n*.055,.007,B)
        m.cylinder(c+d*.569+n*.032,c+d*.569+n*.061,.013,GOLD)
    horizon = [(x,-math.sqrt(.515**2-x*x)) for x in [.51*math.cos(j*P/36) for j in range(37)]]
    skyline = [(-.51,-.071),(-.417,-.067),(-.416,.033),(-.365,.037),(-.36,.112),
               (-.342,.165),(-.324,.112),(-.318,.021),(-.26,.021),(-.25,.058),
               (-.205,.088),(-.16,.058),(-.15,.019),(-.093,.019),(-.09,-.035),
               (.106,-.035),(.107,.033),(.187,.033),(.188,.067),(.217,.12),(.247,.067),
               (.248,.015),(.33,.015),(.331,-.047),(.417,-.048),(.418,-.022),(.51,-.022)]
    def face(x,h):
        return c+n*.042+x*u+h*Z
    m.prism([face(x,h) for x,h in horizon+skyline],n,.008,G,B)
    m.pipe([face(x,h)+n*.008 for x,h in skyline],.004,GOLD)
    m.cylinder(face(-.541,0)+n*.019,face(.541,0)+n*.019,.006,B)
    m.cylinder(c-n*.07,c+n*.078,.029,B,20)
    m.cylinder(c+n*.071,c+n*.086,.018,RED,16)
    m.finish()
    disc = K.Mesh("Map_StarDisc",c)
    disc.cylinder(c-n*.026,c+n*.01,.502,DARK,80)
    rng = random.Random(191)
    for i in range(151):
        p = c+n*.012+polar(rng.random()*2*P,.48*math.sqrt(rng.random()),u,Z)
        mark(disc,p,u,Z,rng.uniform(.004,.014),"M_PaintIvory",4)
    for r in (.19,.302,.478):
        band(disc,c+n*.014,r,.002,.003,B,n,64)
    points = []
    for r,a in goals:
        p = c+n*.018+polar(math.radians(a-60),r,u,Z)
        points.append(p)
        mark(disc,p,u,Z,.039,GOLD)
        mark(disc,p+n*.002,u,Z,.021,"M_PaintIvory")
    disc.pipe([p-n*.001 for p in points],.002,B)
    disc.cylinder(c+n*.015,c+n*.015+polar(-P/6,.381,u,Z),.004,COPPER,10)
    disc.cylinder(c+n*.022+polar(-P/6,.435,u,Z),c+n*.022+polar(-P/6,.492,u,Z),.005,GOLD)
    ob = disc.finish()
    ob.rotation_euler.x = -P/3
    bpy.context.view_layer.update()
    for (r,a),p in zip(goals,points):
        assert (ob.matrix_world@(p-c)-c-n*.018-polar(math.radians(a),r,u,Z)).length<.0001
    ob.rotation_euler.x = 0
    room.spot("map_room_horizon",c+n*.07,(12.77,c.y),(12.77,c.y,c.z),floor=F)


def sight(room):
    # Parked next to the pegs. Reparent the whole frame for the outdoor interaction.
    c = V((13.734,1.261,T+.239))
    u = -U
    m = K.Mesh("Map_HandSight",c)
    m.chamfer_box((13.536,1.196,T+.002),(13.937,1.343,T+.031),W,.007)
    m.lathe([(.062,.03),(.055,.042),(.021,.058),(.018,.074),(.029,.115),
             (.021,.168),(.015,.203),(.033,.226),(.029,.252)],(c.x,c.y,T),D,16)
    m.cylinder(c-.038*Y,c+.051*Y,.024,B,16)
    m.cylinder(c-.027*Y-.14*u,c-.027*Y+.19*u,.009,B,10)
    for a in (0,P/3):
        d = polar(a,1,u,Z)
        m.cylinder(c-.027*Y,c-.027*Y+.189*d,.009,B,10)
        m.cylinder(c-.027*Y+.179*d,c+.047*Y+.179*d,.009,B,10)
    # Sector with six major intervals, stop studs at both limits.
    for j in range(36):
        p,q = [polar(P*k/108,1,u,Z) for k in (j,j+1)]
        m.face([c+Y*.005+d*r for d,r in [(p,.15),(p,.19),(q,.19),(q,.15)]],B,facing=Y)
    ticks(m,c+Y*.006,u,Z,.188,36,P/3)
    m.pipe([c+.004*Y+polar(P*j/108,.151,u,Z) for j in range(37)],.003,GOLD)
    mark(m,c+Y*.007+polar(P/6,.158,u,Z),u,Z,.009,RED)
    frame = m.finish()
    a = P/18
    d = polar(a,1,u,Z)
    q = c+.028*Y
    bar = K.Mesh("Map_SightVane",c)
    bar.cylinder(q-.102*d,q+.208*d,.009,D,12)
    bar.cylinder(q+.117*d,q+.21*d,.005,GOLD,10)
    for h in (-.097,.202):
        band(bar,q+h*d+polar(a+P/2,.024,u,Z),.014,.018,.005,B,d,16)
    bar.cylinder(q+.019*Y,q+.027*Y,.02,COPPER,16)
    bar.face([q+Y*.01+polar(t,r,u,Z) for t,r in [(a-.055,.139),(a+.055,.139),(a,.186)]],GOLD,facing=Y)
    ob = bar.finish()
    ob.parent = frame
    ob.location = (0,0,0)
    ob.rotation_euler.y = P/9
    bpy.context.view_layer.update()
    assert (ob.matrix_world@d-c-polar(P/6,1,u,Z)).length<.0001
    ob.rotation_euler.y = 0
    room.spot("map_room_sight",c,(13.58,1.97),(13.734,1.92,F+1.29),floor=F)
    if TERRACE:
        room.marker("Observing","Stand_map_room_sight",(X,12.84,5.35),(0,1,0),
                    needs="Optional outdoor use of the same carried sight, facing north.")


def lamps(room):
    room.slot("caged_pendant",(X,3.63,F+H-.002),lamp=True)
    room.slot("banker_lamp",(12.166,.774,T+.003),front=(.36,1),lamp=True)
    room.light("Survey",(X,3.63,F+2.215),"spot",energy=4.3,rng=5.06,angle=73,
               shadow=True,size=.12,color=(1,.86,.68),specular=.12,cull=MASK|1)
    for name,y,z,e,r in [("Canopy",3.73,2.61,1.4,4.4),("DoorReturn",6.012,1.97,.8,3.6),
                          ("ChartBounce",1.79,1.94,.9,3.4)]:
        room.light(name,(X,y,F+z),energy=e,rng=r,size=.21,color=(1,.84,.65),specular=0,fog=0,cull=MASK|PUZZLE,fade=(12,3))
    # The carpet and the wallpaper throw light back on the dial, its table and the floor beside it.
    room.light("DialBounce",(12.98,4.92,F+1.33),energy=1.4,rng=2.8,size=.21,color=(1,.84,.65),specular=.05,fog=0,cull=MASK|PUZZLE,fade=(12,3))
    room.light("GreenShade",(12.25,1.05,T+.3),energy=.45,rng=2.6,specular=.1,
               color=(1,.791,.493),size=.086,cull=MASK,fade=(10,3))


class MapRoom(ServiceRoom):
    def write_scene(self):
        super().write_scene()
        path = Path(K.SCENE_DIR)/"map_room.tscn"
        text = path.read_text(encoding="utf8").replace("rooms/map_room.glb","rooms/map_room/map_room.glb")
        # Seen through its door from 6.5 m at most. The far view of the corridor beyond that has no shadow to spare.
        text = re.sub(r"distance_fade_begin = 40\.0\ndistance_fade_shadow = [\d.]+\ndistance_fade_length = [\d.]+",
                      "distance_fade_begin = 6.0\ndistance_fade_shadow = 6.0\ndistance_fade_length = 1.0",text)
        text = text.replace('id="room"]\n','id="room"]\n\n'+LAMP_GLASS_RESOURCE,1)
        count = 0

        def light_layers(asset,root):
            nonlocal text
            data = glb_data(asset)
            def walk(i,parent):
                nonlocal text
                node = data["nodes"][i]
                name = node["name"]
                if "mesh" in node and not name.endswith("-colonly"):
                    mask = 1 | MASK | (K.SHELL_LAYER if name.endswith("_Shell") else 0)
                    text += f'\n[node name="{name}" parent="{parent}"]\nlayers = {mask}\n{LAMP_GLASS if name=="Glow" else ""}'
                for child in node.get("children",[]):
                    walk(child,parent+"/"+name)
            for i in data["scenes"][0]["nodes"]:
                walk(i,root)
            return triangles(data)
        count += light_layers(Path(K.GLB_DIR)/"map_room.glb","Model")
        print("Room before props",count)
        for slot,prop,tf,bare in self.props:
            count += light_layers(Path(K.PROPS_DIR)/prop/(prop+".glb"),f"PropSlots/{slot}/Prop"+("" if bare else "/Model"))
        shadows = sum(l["shadow"] for l in self.lights)
        print("Total including props and collision",count,"lights",len(self.lights),"shadows",shadows)
        assert count<100000 and len(self.lights)<=6 and shadows<=1
        path.write_text(text,encoding="utf8",newline="\n")


def main():
    K.reset()
    K.MATS.clear()
    dest = HERE.parents[2]/"game/art/rooms/map_room"
    dest.mkdir(parents=True,exist_ok=True)
    K.GLB_DIR = str(dest)
    if TERRACE:
        terrace()
        K.reset()
        K.MATS.clear()
    room = MapRoom("map_room","MapRoom")
    shell(room)
    furniture(room)
    contours(room)
    bearings(room)
    dial(room)
    sight(room)
    lamps(room)
    tools_left_out(room)
    # A straight 1.20 m aisle from the desk to the existing narrow portal.
    bpy.context.view_layer.update()
    for ob in bpy.data.objects:
        if ob.type=="MESH":
            for v in ob.data.vertices:
                p = ob.matrix_world@v.co
                if 1.46<p.y<N-.07 and F+.035<p.z<F+2.1:
                    assert abs(p.x-X)>.6, (ob.name,p)
    room.export()
    return room




def tools_left_out(room):
    """Bowed practice sheets under the dividers and the dial's worn travelling box."""
    m = K.Mesh("MapRoom_DraftingTools")
    rng = random.Random(317)
    def leaves(x,y,z,w,h,angles):
        for j,a in enumerate(angles):
            p = V((x+rng.uniform(-.013,.013),y+rng.uniform(-.01,.01),z+.0025*j))
            def at(u,v):
                # Loose corners lifted from the wood.
                lift = .012*(2*u)**6*(v+.5)**4
                return p+polar(a,w*u)+polar(a+P/2,h*v)+lift*Z
            for i in range(12):
                for k in range(5):
                    pts = [((u+i)/12-.5,(v+k)/5-.5) for u,v in UV]
                    m.face([at(u,v) for u,v in pts],PAPER if j%2 else "M_BookPages",
                           facing=Z,uvs=[(u+.5,v+.5) for u,v in pts])
    leaves(13.431,.909,T+.0015,.305,.269,[.085,-.115,.032,.178])
    leaves(11.657,1.222,T+.0015,.257,.26,[-.048,.06,-.19])
    leaves(13.824,3.94,F+.817,.321,.421,[.053,-.14,.037,-.075,.12])
    # Open dividers, with dark steel points and a thumb wheel.
    c = V((13.483,.831,T+.017))
    for a in (1.71,2.38):
        v = polar(a,1)
        m.cylinder(c+v*.008,c+v*.152,.006,B,8)
        m.cylinder(c+v*.15,c+v*.187,.0025,"M_IronWorn",6)
    m.cylinder(c-Z*.006,c+Z*.009,.015,B,16)
    pin(m,c.x,c.y,c.z+.008,.008,D)
    m.cylinder(c+polar(1.62,.063),c+polar(2.47,.063),.002,B)
    for x,y,z,a in [(12.16,1.358,T+.008,.18),(11.701,1.216,T+.013,-.89),
                    (13.766,3.925,F+.834,1.33),(13.823,3.91,F+.835,1.72)]:
        p = V((x,y,z))
        d = polar(a,1)
        m.cylinder(p-d*.083,p+d*.065,.005,RED if a>0 else G,6)
        m.cylinder(p+d*.064,p+d*.076,.004,I,6)
        m.cylinder(p+d*.075,p+d*.082,.002,D,6)
    # Folded survey case with scuffed brass corner caps and a loose carrying handle.
    m.chamfer_box((13.624,4.474,F+.818),(14.053,4.997,F+.925),RED,.013)
    m.chamfer_box((13.619,4.47,F+.921),(14.058,5.001,F+.964),W,.009)
    for y in (4.54,4.93):
        m.chamfer_box((13.612,y-.018,F+.871),(13.626,y+.018,F+.948),B,.002)
        m.box((13.647,y-.013,F+.962),(14.03,y+.013,F+.966),B)
    pulls(m,V((13.624,4.714,F+.865)),Y,-U)
    m.finish()
    placeholder(room,"notes",(13.835,3.94,F+.829),Z,"Keep the practice sheets unlettered.")


if __name__=="__main__":
    main()
