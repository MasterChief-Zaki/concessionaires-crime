"""Blender --background --python build_workshop.py. Villa coordinates in metres."""
from pathlib import Path
import math
import random
import sys

import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "exterior")]
sys.dont_write_bytecode = True
import villa_kit as K
import villa_layout as L
import exterior_layout as E
import build_service_wing as S
from build_games import glb_data, triangles, PUZZLE

ROOM = L.room("service_yard")
MASK = S.OWN_LAYER
WEST, SOUTH = [next(d for d in L.doors_of(ROOM.key) if d.key == key)
               for key in ("corridor_yard", "yard_outside")]
WIN, YARD = [next(o for o in E.OPENINGS if o.room == ROOM.key and o.face == side) for side in "ES"]
W, D, P = "M_WoodScrubbed", "M_Wood", "M_PaintJoinery"
B, IR, ST, C = "M_Brass", "M_IronWorn", "M_Tinned", "M_Copper"
IV, G, R = "M_PaintIvory", "M_EnamelGreen", "M_SalonLineRed"
X, Y, Z = Vector((1,0,0)), Vector((0,1,0)), K.Z
TAU, sin, cos = math.tau, math.sin, math.cos
T = .88
Mesh = S.Mesh


class Workshop(S.ServiceRoom):
    def write_scene(self):
        super().write_scene()
        path = Path(K.SCENE_DIR) / "workshop.tscn"
        scene = path.read_text(encoding="utf8").replace("rooms/workshop.glb", "rooms/workshop/workshop.glb")
        data = glb_data(Path(K.GLB_DIR) / "workshop.glb")
        count = triangles(data)

        # Preserve default lighting and the decal layer. Target the instance children by name.
        def layers(asset, root):
            lines = []
            def walk(index, parent):
                node = asset["nodes"][index]
                name = node["name"]
                if "mesh" in node and not name.endswith("-colonly"):
                    mask = 1 | MASK | (K.SHELL_LAYER if name.endswith("_Shell") else 0)
                    lines.append(f'[node name="{name}" parent="{parent}"]\nlayers = {mask}\n')
                for child in node.get("children", []):
                    walk(child, parent + "/" + name)
            for i in asset["scenes"][0]["nodes"]:
                walk(i, root)
            return "\n".join(lines)

        scene += "\n" + layers(data, "Model")
        for slot, prop, *_ in self.props:
            asset = glb_data(Path(K.PROPS_DIR) / prop / (prop + ".glb"))
            count += triangles(asset)
            scene += "\n" + layers(asset, f"PropSlots/{slot}/Prop/Model")
        path.write_text(scene, encoding="utf8", newline="\n")
        shadows = sum(l["shadow"] for l in self.lights)
        print("Workshop total incl. props & collision", count, "lamps", len(self.lights), "shadows", shadows)
        assert count < 85000 and len(self.lights) <= 5 and shadows <= 1



def shell(room):
    x0,y0,x1,y1 = ROOM.rect
    h = ROOM.height
    assert ROOM.z == 0 and ROOM.rect == (19.1,-2.4,22,3) and h == 3.2
    assert WEST.at == (18.85,.3) and WEST.width == 1 and WEST.height == 2.4
    assert SOUTH.at == (YARD.at,-2.65) and SOUTH.width == YARD.width and SOUTH.height == YARD.spring
    assert abs(YARD.plane+YARD.depth-y0)<1e-5 and abs(WIN.plane-WIN.depth-x1)<1e-5
    assert (WIN.light, YARD.light) == ("real", "lit") and WIN.shutters == "none"
    walls = S.shell(ROOM.rect,0,h,{
        "w":[(WEST.key,"way",WEST.at[1],WEST.width/2,0,WEST.height,x0-WEST.at[0])],
        "s":[(SOUTH.key,"shut",YARD.at,YARD.width/2,0,YARD.spring,S.OUT,YARD.head)],
        "e":[(WIN.key,"window",WIN.at,WIN.width/2,WIN.sill,WIN.spring,S.OUT,WIN.head,WIN.rise)]})
    sh, trim, glass, ceil = [Mesh("Workshop_"+n) for n in ("Shell","Joinery","Window_Glass","Ceiling")]
    for side,(w,holes) in walls.items():
        K.build_wall(sh,w,0,h,holes,"M_Limewash","M_Limewash")
        tiled = side in "en"
        S.band(sh,w,holes,.01,1.27 if tiled else 1.3,"M_TileWhite" if tiled else "M_PaintService",.006)
        back = dict(n="+y",s="-y",e="+x",w="-x")[side]
        for low,high,depth,mat in ((.002,.12,.02,"M_StoneTread"),
                                   (1.27 if tiled else 1.3,1.296 if tiled else 1.322,.013,G if tiled else "M_MarbleDark")):
            for a,b in K.spans_without(w,.021,w.length-.021,holes,pad=.081,below=high):
                K.wall_box(trim,w,a,b,low,high,0,depth,mat,skip=(back,))
        S.block(room,w,holes,h)
        for o in holes:
            if side != "e":
                S.architrave(trim,w,o,.08,.03,P)
                if side == "s":
                    S.shut(room,trim,w,o,P,True)
                    # Sink the hidden backs of braces, ledges and iron straps a fraction
                    # into their seats on this leaf, leaving the shared door alone.
                    leaf = bpy.data.objects["DoorLeaf_"+o.key].data
                    backs = [f for f in leaf.polygons if f.normal.y < -.9999 and
                             min(abs(f.center.y-k) for k in (.002,.026)) < .00001]
                    for index,f in enumerate(backs):
                        for i in f.vertices:
                            leaf.vertices[i].co.y -= .0003+.00004*index
                    leaf.update()
                continue
            assert abs(o.apex()-WIN.apex)<1e-5 and abs(o.s-w.length/2)<1e-5
            for m,off,mat in ((glass,-.116,"M_Glass"),(trim,-.087,"M_LatticeOpen")):
                m.face([w.at(u,z,off) for u,z in o.outline()],mat,facing=w.n)
            S.architrave(trim,w,o,.052,.023,P)
            a,b = o.s-o.a,o.s+o.a
            for level in (1.334,1.87,2.372):
                K.wall_box(trim,w,a+.002,b-.002,level-.026,level+.026,-.077,.021,P)
            for u in (a+.027,o.s,b-.027):
                K.wall_box(trim,w,u-.021,u+.021,1.304,2.41,-.072,.028,P)
            K.wall_box(trim,w,a-.09,b+.09,1.249,1.313,-.081,.096,"M_StoneTread")
    S.flat(sh,ROOM.rect,0,"M_StoneFlag")
    S.flat(ceil,ROOM.rect,h,"M_Limewash",False)
    S.slab(room,ROOM.rect,0)
    threshold = (WEST.at[0],-.2,x0,.8)
    S.flat(trim,threshold,0,"M_StoneTread")
    S.slab(room,threshold,0)
    for mesh in sh,trim,glass,ceil:
        mesh.finish()


def balance(room):
    x,y,h = 21.49,-.96,1.20
    frame = Mesh("Workshop_BalanceBed")
    frame.chamfer_box((x-.156,y-.584,T-.002),(x+.156,y+.584,T+.064),D,.011)
    for s in (-1,1):
        frame.cylinder((x+s*.084,y-.544,.974),(x+s*.084,y+.544,.974),.015,B,12)
        frame.chamfer_box((x-.122,y+s*.54-.018,.936),(x+.122,y+s*.54+.018,1.043),IR)
    frame.box((x-.162,y-.448,.897),(x-.149,y+.448,.932),B)
    for i in range(-5,6):
        u = y+i*.08
        frame.box((x-.163,u-.002,.914 if i else .9),(x-.161,u+.002,.93),IR)
    frame.finish()
    slide = Mesh("Workshop_Fulcrum",(x,y,h))
    slide.chamfer_box((x-.12,y-.043,.96),(x+.12,y+.043,1.014),G)
    for a in (-.065,.044):
        slide.prism([(x+a,y+b,z) for b,z in ((-.042,1.009),(.042,1.009),(.012,h),(-.012,h))],X,.021,B)
    slide.cylinder((x-.08,y,h),(x+.08,y,h),.016,IR,16)
    slide.cylinder((x-.193,y,.988),(x-.111,y,.988),.014,IR,12)
    slide.cylinder((x-.209,y,.988),(x-.181,y,.988),.034,B,16)
    slide.prism([(x-.19,y+b,z) for b,z in ((-.016,.976),(.016,.976),(0,.93))],X,.007,R)
    slide.finish()
    beam = Mesh("Workshop_Beam",(x,y,h))
    beam.chamfer_box((x-.032,y-.523,h-.026),(x+.032,y+.523,h+.026),IR)
    beam.box((x-.034,y-.512,h-.006),(x-.03,y+.512,h+.006),B)
    for side,num in ((-1,2),(1,3)):
        u = y+side*.4
        beam.chamfer_box((x-.127,u-.072,h+.024),(x+.127,u+.072,h+.043),G)
        for i in range(num):
            # Pantry scale weight profile enlarged into equal units.
            r = .034
            k = r*1.9
            beam.lathe([(r*a,k*b) for a,b in ((.94,0),(1,.05),(1,.9),(.9,1),(.32,1.03),
                                               (.26,1.25),(.45,1.42),(.36,1.6))],
                       (x+(i-(num-1)/2)*.08,u,h+.042),B,18,cap_top=True)
    beam.prism([(x+.02,y+b,h+z) for b,z in ((-.018,.01),(.018,.01),(0,.218))],X,.009,R)
    ob = beam.finish()

    def rock(stop):
        offset = stop*.08
        torque = 3*(.4-offset)-2*(.4+offset)
        angle = 0 if abs(torque)<1e-6 else math.copysign(.125,-torque)
        ob.rotation_euler.x = angle
        ob.location = Vector((x,y+offset,h))-Matrix.Rotation(angle,3,"X") @ (Y*offset)
        bpy.data.objects["Workshop_Fulcrum"].location.y = y+offset
        bpy.context.view_layer.update()
        assert (ob.matrix_world @ (Y*offset)-Vector((x,y+offset,h))).length < .0001
        assert min((ob.matrix_world @ Vector(p)).z for p in ob.bound_box)>1.043
        return angle

    assert [i for i in range(-5,6) if rock(i)==0] == [1]
    rock(0)
    room.spot("workshop_balance",(x,y,1.1),(20.56,y),(20.72,y,1.49))


def gear(m,centre,n,mat,phase=0):
    c = Vector(centre)
    r = .0075*n
    root = r-.014
    m.lathe([(root-.023,-.018),(root,-.018),(root,.018),(root-.023,.018),
             (root-.023,-.018)],c,mat,n*2,"x")
    for j in range(n):
        a = TAU*(j+phase)/n
        def radial(t):
            return Y*cos(t)+Z*sin(t)
        m.prism([c-X*.016+radial(a+k*TAU/n)*radius for k,radius in
                 ((-.31,root-.004),(-.14,r+.011),(.14,r+.011),(.31,root-.004))],X,.032,mat)
        if j%(n//6)==0:
            m.cylinder(c+.02*radial(a),c+(root-.014)*radial(a),.013,mat,8)
    m.cylinder(c-X*.026,c+X*.026,.036,mat,16)


def drive(room):
    x,y,z = 21.35,1.02,1.26
    q = y+.36
    base = Mesh("Workshop_GearBed")
    base.chamfer_box((21.325,.739,T-.003),(21.944,1.808,.956),D,.012)
    base.chamfer_box((21.821,.781,.95),(21.93,1.765,1.464),G,.018)
    for v in (q,y):
        base.chamfer_box((21.401,v-.034,.948),(21.449,v+.034,z+.006),IR,.01)
        base.cylinder((21.39,v,z),(21.454,v,z),.047,B,20)
        base.cylinder((21.81,v,z),(21.845,v,z),.062,B,24)
    # Index rail behind the pointer; the wide ivory graduation is home.
    base.lathe([(.329,-.009),(.343,-.009),(.343,.009),(.329,.009),(.329,-.009)],
               (21.516,q,z),IR,64,"x")
    for j in range(24):
        a = TAU*j/24
        d = Y*sin(a)+Z*cos(a)
        c = Vector((21.503,q,z))
        base.cylinder(c+d*.338,c+d*(.301 if j%8==0 else .322),.008 if j%8==0 else .004,IV if j%8==0 else B)
    base.finish()
    # Turn the service lift's wheel so its spindle enters the gearbox.
    wheel = S.Bit("Workshop_Crank")
    S.wheel(wheel,(0,0,0),.197,.049,6,G,B,48)
    wheel.rod((0,0,0),(.14,.001,-.121),.021,B,12)
    ob = wheel.done()
    ob.data.transform(Matrix.Rotation(-TAU/4,4,"Z"))
    ob.location = (x,y,z)
    handle = Mesh("Workshop_Grip",(x,y-.14,z-.121))
    handle.cylinder((x-.188,y-.14,z-.121),(x+.04,y-.14,z-.121),.012,B,12)
    handle.lathe([(.018,-.18),(.027,-.169),(.022,-.144),(.018,-.08),(.026,-.059),(.017,-.049)],
                 (x,y-.14,z-.121),D,18,"x",cap_top=True,cap_bottom=True)
    grip = handle.finish()
    grip.parent = ob
    grip.location -= ob.location
    shaft = Mesh("Workshop_Input",(x,y,z))
    shaft.cylinder((x-.042,y,z),(21.88,y,z),.021,IR,16)
    shaft.finish()
    shift = Mesh("Workshop_SlidingPair",(21.475,y,z))
    gear(shift,(21.475,y,z),12,B)
    gear(shift,(21.71,y,z),18,C)
    shift.cylinder((21.498,y,z),(21.694,y,z),.028,ST,18)
    shift.finish()
    output = Mesh("Workshop_Output",(21.56,q,z))
    gear(output,(21.56,q,z),36,B,.5)
    gear(output,(21.71,q,z),30,IR,.5)
    output.cylinder((21.396,q,z),(21.848,q,z),.019,ST,16)
    output.finish()
    pointer = Mesh("Workshop_Pointer",(21.48,q,z))
    pointer.prism([(21.48,q+u,z+v) for u,v in ((-.019,-.063),(.019,-.063),(.013,.246),
                                             (.03,.246),(0,.31),(-.03,.246),(-.013,.246))],X,.012,R)
    pointer.cylinder((21.464,q,z),(21.505,q,z),.025,B,16)
    pointer.finish()
    lever = Mesh("Workshop_Clutch",(21.485,.82,.962))
    lever.cylinder((21.485,.82,.946),(21.485,.69,1.114),.011,ST,12)
    lever.cylinder((21.485,.701,1.1),(21.485,.663,1.151),.026,R,14)
    lever.finish()
    # Mitre boxes enclose the two right angle transfers.
    case = Mesh("Workshop_Bearings")
    for u in (y,1.924,2.604):
        case.chamfer_box((21.814,u-.071,.876),(21.947,u+.071,z+.071),G,.012)
        for h in (.938,1.22):
            case.cylinder((21.806,u,h),(21.834,u,h),.014,B,6)
    case.finish()
    line = Mesh("Workshop_LineShaft",(21.877,y,z))
    line.cylinder((21.877,y,z),(21.877,2.61,z),.026,ST,16)
    for u in (1.815,2.48):
        line.cylinder((21.877,u,z),(21.877,u+.035,z),.045,B,20)
    line.finish()
    room.spot("workshop_gears",(21.38,1.241,z),(20.52,1.23),(20.642,1.08,1.518))


def drum(room):
    y,z = 2.604,1.26
    body = Mesh("Workshop_PinDrum",(21,y,z))
    body.cylinder((20.627,y,z),(21.376,y,z),.141,D,48)
    body.cylinder((20.469,y,z),(21.876,y,z),.027,ST,20)
    for x in (20.629,20.864,21.136,21.374):
        body.cylinder((x-.013,y,z),(x+.013,y,z),.148,B,40)
    frame = Mesh("Workshop_DrumBed")
    frame.chamfer_box((20.479,2.322,.876),(21.57,2.892,.96),D,.012)
    for x in (20.563,21.452):
        frame.chamfer_box((x-.034,2.476,.954),(x+.034,2.736,z+.01),G,.008)
        frame.cylinder((x-.046,y,z),(x+.046,y,z),.068,IR,24)
        frame.chamfer_box((x-.028,2.759,.947),(x+.028,2.83,1.715),IR)
    frame.chamfer_box((20.54,2.582,1.493),(21.472,2.807,1.534),G)
    frame.chamfer_box((20.52,2.747,1.686),(21.492,2.781,1.8),D)
    colors = (R,IV,G)
    for i,k in enumerate((0,2,1,0)):
        u = 20.728+.18*i
        frame.cylinder((u,2.736,1.744),(u,2.755,1.744),.044,B,20)
        frame.cylinder((u,2.732,1.744),(u,2.74,1.744),.035,colors[k],20)
    for i,x in enumerate((20.754,21,21.246)):
        frame.cylinder((x,y,1.481),(x,y,1.55),.027,B,14)
        flag = Mesh(f"Workshop_Flag_{i}",(x,y,1.41))
        flag.cylinder((x,y,1.41),(x,y,1.624),.011,ST,12)
        flag.chamfer_box((x-.068,y-.014,1.565),(x+.068,y+.014,1.644),colors[i],.009)
        flag.finish()
        for j in range(4):
            d = Z*sin(j*TAU/4)-Y*cos(j*TAU/4)
            c = Vector((x,y,z))
            body.cylinder(c+d*.135,c+d*.146,.033,IR,14)
            pin = Mesh(f"Workshop_Pin_{j}_{i}",c+d*.145)
            pin.cylinder(c+d*.108,c+d*.149,.014,B,12)
            pin.cylinder(c+d*.147,c+d*.155,.023,colors[i],14)
            part = pin.finish()
            part["row"] = j
    parent = body.finish()
    for part in bpy.context.scene.objects:
        if part.name.startswith("Workshop_Pin_"):
            part.parent = parent
            part.location -= parent.location
    frame.finish()
    room.spot("workshop_drum",(21,2.444,1.369),(20.91,1.61),(21,1.773,1.594))


def counter(room):
    y,z = 2.604,1.26
    base = Mesh("Workshop_Register")
    base.chamfer_box((19.754,2.324,T-.002),(20.47,2.871,.99),D,.014)
    for x in (19.84,20.392):
        base.chamfer_box((x-.04,2.413,.984),(x+.04,2.794,1.421),G,.016)
        base.cylinder((x-.06,y,z),(x+.06,y,z),.075,B,24)
        base.cylinder((x,2.405,z),(x,2.43,z),.026,B,12)
    base.cylinder((19.761,y,z),(20.5,y,z),.023,IR,18)
    for h in (1.207,1.313):
        base.cylinder((19.841,2.396,h),(20.39,2.396,h),.009,B,10)
    base.finish()
    for k,x in enumerate((19.99,20.242)):
        roll = Mesh(("Workshop_Tens","Workshop_Units")[k],(x,y,z))
        for side in (-1,1):
            a = x+side*.104
            roll.cylinder((a-.011,y,z),(a+.011,y,z),.18,B,40)
        # Domino faces keep the decimal sequence readable without text.
        for i in range(10):
            a = i*TAU/10
            normal = -Y*cos(a)+Z*sin(a)
            up = Z*cos(a)+Y*sin(a)
            c = Vector((x,y,z))+normal*.169
            roll.prism([c+X*u+up*v for u,v in ((-.097,-.054),(.097,-.054),(.097,.054),(-.097,.054))],
                       normal,.005,IV if i else G,IR)
            for index in (0,8,2,6,4,3,5,1,7)[:i]:
                p = c+X*((index%3-1)*.039)+up*((index//3-1)*.029)
                roll.cylinder(p+normal*.004,p+normal*.006,.011,IR,10)
        ob = roll.finish()
        ob.rotation_euler.x = TAU*.8 if k else 0
    pawl = Mesh("Workshop_CarryPawl",(20.116,2.658,1.057))
    pawl.cylinder((20.116,2.658,1.057),(20.116,2.441,1.16),.008,R,10)
    pawl.cylinder((20.105,2.658,1.057),(20.128,2.658,1.057),.022,B,16)
    pawl.finish()
    room.spot("workshop_carry",(20.12,2.424,z),(20.12,1.57),(20.12,1.872,1.38))

def bench(room):
    m = Mesh("Workshop_Bench")
    rng = random.Random(187)
    # Broad planks with a single replacement; iron dogs and old mortises.
    for i in range(4):
        u = 21.173+i*.195
        m.chamfer_box((u,-1.99,.79),(u+.193,2.184,T),W if i!=2 else "M_WoodWarmDull",.005)
        v = 2.19+i*.194
        m.chamfer_box((19.254,v,.79),(21.957,v+.192,T),W,.005)
        for y in (-1.89,2.083):
            m.cylinder((u+.071,y,.874),(u+.071,y,.882),.012,IR,8)
        for x in (19.336,21.838):
            m.cylinder((x,v+.092,.875),(x,v+.092,.882),.011,IR,8)
    for i in range(21):
        y = -1.73+.182*i
        m.cylinder((21.245,y,.876),(21.245,y,.881),.013,D,10)
    for i in range(65):
        x = rng.uniform(21.22,21.74)
        y = rng.choice((.1,.53,-1.76,1.916))+rng.uniform(-.102,.095)
        z = .88045+.000012*i
        m.face([(x,y,z),(x+.006,y,z),(x+rng.uniform(.025,.15),y+rng.uniform(-.093,.094),z)],D,facing=Z)
    def leg(x,y):
        m.chamfer_box((x-.053,y-.053,.003),(x+.053,y+.053,.798),D,.005)
        m.chamfer_box((x-.058,y-.058,.001),(x+.058,y+.058,.087),IR,.006)
        for h in (.727,.679,.195):
            m.cylinder((x-.059,y,h),(x-.042,y,h),.011,B,8)
    for x in (21.268,21.874):
        for y in (-1.89,-.536,.832,2.084):
            leg(x,y)
        m.box((x-.035,-1.927,.645),(x+.035,2.155,.794),D)
        m.box((x-.036,-1.911,.154),(x+.036,2.121,.225),D)
    for y in (2.286,2.862):
        for x in (19.356,20.59,21.823):
            leg(x,y)
        m.box((19.311,y-.035,.648),(21.85,y+.035,.795),D)
        m.box((19.315,y-.032,.16),(21.838,y+.032,.224),D)
    for x in (19.36,20.59,21.82):
        m.box((x-.027,2.282,.664),(x+.027,2.878,.786),D)
    for y in (-1.89,-.536,.832,2.084):
        m.box((21.264,y-.032,.661),(21.899,y+.032,.784),D)
    # Open lower shelf and fixed trays for offcuts.
    for i in range(3):
        m.box((19.32,2.298+i*.18,.218),(21.844,2.469+i*.18,.252),W)
    for i in range(12):
        x = rng.uniform(19.51,21.17)
        y = 2.366+i%4*.109
        z = .25+i//4*.067
        m.chamfer_box((x,y,z),(x+rng.uniform(.31,.58),y+.097,z+.066),rng.choice((D,W,"M_WoodWarm")))
    for j,y in enumerate((-1.773,1.094)):
        m.chamfer_box((21.249,y,.397),(21.829,y+.822,.659),D)
        for i in range(2):
            a = y+.014+i*.401
            m.chamfer_box((21.22,a,.413),(21.264,a+.387,.633),"M_WoodWarm")
            m.cylinder((21.173,a+.19,.536),(21.232,a+.19,.536),.017,B,12)
            m.cylinder((21.166,a+.19,.536),(21.186,a+.19,.536),.031,IR,14)
    m.finish()
    # The bench tops are solid by themselves, so that things can lie between the machines.
    for a,b in (((21.149,-1.99,0),(21.99,2.185,.878)),((19.254,2.19,0),(21.99,2.967,.878)),
                ((21.31,-1.53,.878),(21.99,-.36,1.42)),((21.31,.76,.878),(21.99,1.79,1.5)),((21.2,.12,.878),(21.63,.41,1.17)),
                ((19.74,2.32,.878),(20.42,2.99,1.45)),((20.43,2.32,.878),(21.56,2.99,1.8)),((19.24,2.68,1.547),(20.48,2.99,2.4))):
        room.solid(a,b)


def vice():
    x,y = 21.415,.298
    m = Mesh("Workshop_Vice")
    m.lathe([(.137,.878),(.142,.891),(.121,.909),(.083,.92),(.078,1.003)],
            (x,y,0),IR,28,cap_top=True)
    m.chamfer_box((21.234,.222,.926),(21.664,.374,1.017),G,.014)
    m.chamfer_box((x-.042,.203,.97),(x+.074,.393,1.133),G,.014)
    m.chamfer_box((21.193,.236,.93),(21.301,.36,1.125),G,.011)
    for u in (21.229,21.363):
        m.chamfer_box((u,.177,1.085),(u+.083,.418,1.15),IR,.006)
    m.cylinder((21.133,y,.976),(21.491,y,.976),.021,ST,18)
    m.cylinder((21.125,y,.976),(21.186,y,.976),.046,IR,14)
    d = Vector((0,.49,.872))
    c = Vector((21.154,y,.976))
    m.cylinder(c-d*.193,c+d*.126,.011,ST,12)
    for a in (-.193,.126):
        m.cylinder(c+d*(a-.015),c+d*(a+.015),.02,B,12)
    # A short piece of copper clamped between steel jaws, one end bent over.
    m.pipe([(21.337,.122,1.154),(21.337,.458,1.154),(21.338,.492,1.159),
            (21.338,.511,1.184),(21.338,.511,1.271)],.025,C,18)
    for i in range(4):
        m.cylinder((21.29,.225+.047*i,1.149),(21.29,.225+.047*i,1.152),.008,ST,6)
    m.finish()


def stores(room):
    m = Mesh("Workshop_Stores")
    rng = random.Random(934)
    # Pigeonholes above the register. A few bins have lost their pulls.
    m.chamfer_box((19.282,2.743,1.547),(20.436,2.971,2.36),D,.008)
    for i in range(5):
        for j in range(4):
            x,z = 19.305+i*.224,1.57+j*.194
            y = rng.uniform(2.688,2.724)
            m.chamfer_box((x,y,z),(x+.212,2.759,z+.181),rng.choice(("M_WoodWarm",D,W)),.006)
            if (i,j) not in ((1,2),(4,0),(2,3)):
                m.lathe([(.022,-.043),(.023,-.034),(.012,-.026),(.012,.005)],
                        (x+.106,y,z+.079),B,12,"y",cap_bottom=True)
            for u in (.019,.193):
                m.cylinder((x+u,y-.002,z+.15),(x+u,y+.005,z+.15),.005,IR,7)
    m.chamfer_box((19.245,2.655,2.352),(20.47,2.978,2.399),D)
    def can(x,y,z,r,h,mat):
        m.lathe([(r*.93,0),(r,.006),(r,h-.012),(r*.91,h)],(x,y,z),mat,18,cap_top=True)
        for u in (.014,h-.026):
            m.lathe([(r*.99,u),(r*1.04,u+.002),(r*1.04,u+.009),(r*.99,u+.011)],(x,y,z),IR,18)
    for x in (19.42,19.622,19.914,20.078,20.241):
        can(x,rng.uniform(2.766,2.841),2.397,.076,rng.uniform(.128,.289),rng.choice((C,ST,G)))
    # Oil can with a bent spout on a scarred end of the bench.
    c = Vector((21.495,-1.79,.878))
    m.lathe([(.084,0),(.086,.012),(.08,.063),(.042,.102),(.023,.119),(.021,.146)],c,C,24,cap_top=True)
    m.pipe([c+Vector(p) for p in ((0,0,.135),(0,0,.174),(-.034,.025,.213),(-.142,.083,.273))],.008,B,10)
    m.pipe([c+Vector((.072+.056*sin(i*math.pi/12),0,.061-.049*cos(i*math.pi/12)))
            for i in range(13)],.009,IR,8)
    can(21.787,-1.669,.879,.093,.162,ST)
    for i in range(6):
        a = i*TAU/6
        m.cylinder((21.79,-1.665,1.026),(21.79+.081*sin(a),-1.665+.081*cos(a),rng.uniform(1.15,1.345)),.011,W,8)
    for i in range(3):
        can(21.71+.101*(i%2),1.932+.125*i%0.24,.878,.045,.104+i*.045,(C,ST,G)[i])
    # Hand tools hung from pegs, polished wooden handles above the balance.
    for z in (1.558,1.912):
        m.chamfer_box((21.909,-1.987,z),(21.981,-.297,z+.098),D,.006)
    for i in range(9):
        y = -1.876+i*.178
        h = 1.945 if i%3 else 1.59
        for a in (-.039,.039):
            m.cylinder((21.783,y+a,h),(21.93,y+a,h),.01,B,10)
        x = 21.835
        if i%2:
            m.chamfer_box((x-.035,y-.112,h+.009),(x+.035,y+.096,h+.076),IR,.009)
            m.lathe([(.025,-.383),(.031,-.361),(.02,-.204),(.026,.078)],(x,y,h),W,12,cap_bottom=True,cap_top=True)
        else:
            m.lathe([(.018,-.062),(.031,.024),(.032,.103),(.019,.15)],(x,y,h),"M_WoodWarm",14,cap_top=True)
            m.cylinder((x,y,h-.076),(x,y,h-.039),.021,B,12)
            m.chamfer_box((x-.008,y-.016,h-.261-.013*i),(x+.008,y+.016,h-.069),ST,.002)
    # Coil and loose end on the west wall, outside the entrance swing.
    m.chamfer_box((19.119,1.138,1.837),(19.193,2.094,1.951),W)
    for y in (1.23,1.503,1.78,1.99):
        m.cylinder((19.16,y,1.892),(19.34,y,1.892),.016,D,12)
    for j in range(5):
        m.pipe([(19.217+j*.023+.009*sin(a*3),1.504+(.199+j*.003)*sin(a),1.55+(.361+.009*cos(j))*cos(a))
                for a in [i*TAU/40 for i in range(41)]],.012,"M_Rope",8)
    m.pipe([(19.281,1.367,1.815),(19.276,1.308,1.555),(19.259,1.341,.916),(19.295,1.315,.801)],.012,"M_Rope",8)
    m.finish()
    room.slot("wooden_crate",(19.47,-1.966,.40),front=(-.11,-1),scale=.77)

def lighting(room):
    x,y = 21.192,1.169
    m = Mesh("Workshop_EnamelShade")
    p = (x,y,0)
    m.lathe([(.023,3.113),(.047,3.163),(.09,3.178),(.09,3.202)],p,IR,20)
    m.cylinder((x,y,2.352),(x,y,3.114),.008,IR,10)
    m.lathe([(.062,2.304),(.071,2.333),(.043,2.365),(.039,2.404),(.015,2.421)],p,B,24)
    m.lathe([(.319,2.134),(.326,2.157),(.271,2.17),(.14,2.248),(.108,2.315),(.043,2.329)],p,G,48)
    m.lathe([(.045,2.294),(.1,2.276),(.131,2.24),(.26,2.157),(.319,2.131)],p,"M_EnamelLit",48)
    m.lathe([(.317,2.13),(.33,2.132),(.331,2.146),(.322,2.151)],p,"M_EnamelRim",48)
    m.lathe([(.008,2.092),(.047,2.109),(.064,2.159),(.051,2.198),(.029,2.246),(.033,2.301)],
            p,"M_BulbShaded",24,cap_bottom=True)
    m.pipe([(x,y,3.189),(x,.4,3.187),(x,-1.433,3.187),(19.121,-1.433,3.187),
            (19.121,-1.433,2.014)],.009,IR,10)
    m.finish()
    room.light("Enamel",(x,y,2.066),"spot",energy=4.05,rng=4.25,shadow=True,angle=71,
               color=(1,.86,.66),specular=.15,size=.086,cull=MASK|1)
    room.light("Bounce",(20.464,.89,2.436),energy=1.4,rng=4.4,color=(1,.86,.68),specular=0,fog=0,cull=MASK|PUZZLE)
    room.light("YardEnd",(20.558,-1.189,2.04),energy=.7,rng=3.4,color=(1,.82,.62),specular=0,fog=0,cull=MASK|PUZZLE)
    room.light("Return",(20.253,1.977,1.966),energy=.6,rng=2.96,color=(1,.82,.62),specular=0,fog=0,cull=MASK|PUZZLE)
    room.light("Window",(21.941,.3,1.946),"spot",energy=1.73,rng=3.39,angle=65,
               color=(.51,.702,1),fwd=tuple(Vector((-1,0,-.879)).normalized()),size=.23,specular=0,cull=MASK)
    for a,b in ((19.62,.31),(20.61,-.832),(20.49,1.487),(20.566,-2.01)):
        room.decal("decal_scuff.png",(a,b,0),Z,(1.09,.824),depth=.115,alpha=.76,up=(0,1,0))
    for v in (-1.353,1.298):
        room.decal("decal_grime.png",(21.995,v,1.443),(-1,0,0),(1.18,1.724),alpha=.65)

def fittings(room):
    m = Mesh("Workshop_Fittings")
    # A plumb index at the middle of the beam and a fixed horizon.
    m.chamfer_box((21.628,-1.25,.906),(21.688,-1.183,1.401),G)
    m.chamfer_box((21.628,-.737,.906),(21.688,-.67,1.401),G)
    m.chamfer_box((21.618,-1.28,1.373),(21.681,-.64,1.477),D)
    for i in range(-3,4):
        y = -.96+i*.04
        m.box((21.613,y-.004,1.383),(21.622,y+.004,1.453 if not i else 1.41),IV)
    # A mechanical release cable runs from the bed to the clutch.
    m.pipe([(21.655,-.717,.942),(21.795,-.717,.942),(21.827,-.682,.942),
            (21.827,.787,.942),(21.809,.821,.942),(21.427,.821,.942)],.012,C,12)
    for y in (-.522,.17,.584):
        m.chamfer_box((21.795,y-.018,.879),(21.859,y+.018,.958),IR)
    m.chamfer_box((21.409,.769,.951),(21.641,.866,.976),IR)
    for x in (21.485,21.57):
        m.cylinder((x,.791,.974),(x,.791,.981),.012,B,12)
    # A spare belt and a pair of hanging saws over the crate.
    m.chamfer_box((19.115,-2.21,1.699),(19.182,-.556,1.825),D)
    for y in (-2.067,-1.803,-1.294,-.799):
        m.cylinder((19.162,y,1.77),(19.306,y,1.77),.013,B,10)
    for j,y in enumerate((-2.067,-1.803)):
        h = .832+j*.152
        m.prism([(19.244,y+a,z) for a,z in ((-.073,1.655),(.072,1.655),(.071,h),(.012,h))],X,.006,ST)
        for i in range(26):
            z = h+.024*i
            m.prism([(19.245,y+.068,z), (19.245,y+.086,z+.013),
                     (19.245,y+.068,z+.023)],X,.004,ST)
        m.chamfer_box((19.226,y-.105,1.612),(19.279,y+.107,1.68),"M_WoodWarm")
        m.pipe([(19.253,y+a,z) for a,z in ((-.079,1.657),(-.101,1.77),(-.086,1.819),
                (.082,1.819),(.098,1.736),(.07,1.661))],.021,D,10)
    for j in range(2):
        m.lathe([(.315,-.026),(.322,-.026),(.322,.026),(.315,.026),(.315,-.026)],
                (19.217+j*.056,-1.292,1.47),"M_Leather",48,"x")
    # Apron gathered on the end hook. Curved hem clear of the bucket.
    def cloth(i,j):
        u,t = i/18-0.5,j/22
        spread = .076+.51*min(1,t*2.53)
        return (19.236+.044*(1-t)+.023*sin(29*u+2*t)+.013*sin(15*u-3*t),
                -.753+u*spread+.042*sin(t*4),1.775-1.157*t-.141*abs(u)+.021*sin(9*u)*t)
    for i in range(18):
        for j in range(22):
            m.face([cloth(i+a,j+b) for a,b in ((0,0),(1,0),(1,1),(0,1))],"M_Sacking",facing=X,smooth=True)
    for i in (0,18):
        m.pipe([cloth(i,j) for j in range(23)],.005,"M_Leather",6)
    m.pipe([cloth(0,0),(19.268,-.802,1.802),cloth(18,0)],.009,"M_Rope",8)
    m.finish()
    # The green shade and tool silhouettes are kept out of the walking strip.
    assert 21.125-19.90 >= 1.2 and 21.35-.188 > 21.10

def main():
    S.S.reset()
    K.GLB_DIR = str(HERE.parents[2]/"game/art/rooms/workshop")
    room = Workshop("workshop","Workshop")
    shell(room)
    bench(room)
    vice()
    stores(room)
    fittings(room)
    lighting(room)
    balance(room)
    drive(room)
    drum(room)
    counter(room)
    room.slot("kitchen_stool",(21.383,-.218,0),front=(-1,.34))
    room.slot("wooden_crate",(19.49,-1.978,0),front=(.17,-1))
    room.slot("enamel_pail",(19.37,-1.386,0),scale=.91)
    room.export()


if __name__ == "__main__":
    main()
