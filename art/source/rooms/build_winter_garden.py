"""Winter garden. blender -b --factory-startup -P art/source/rooms/build_winter_garden.py"""
from math import cos, sin, pi, tau
from pathlib import Path
import random
import sys

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "exterior")]
sys.dont_write_bytecode = True
import villa_kit as K
import villa_layout as L
import exterior_layout as E
from build_service_wing import ServiceRoom, OWN_LAYER as MASK, LAMP_GLASS, LAMP_GLASS_RESOURCE
from build_games import glb_data, triangles, millwork

ROOM = L.room("garden_room")
DOORS = {d.key: d for d in L.doors_of(ROOM.key)}
JIB = DOORS["library_garden_room"]
OUT = DOORS["garden_room_garden"]
OPENINGS = [o for o in E.OPENINGS if o.room == ROOM.key]
X, Y, Z = Vector((1,0,0)), Vector((0,1,0)), K.Z
W, D, B = "M_Joinery", "M_JoineryDark", "M_Brass"
G, I, R = "M_PaintGreen", "M_PaintIvory", "M_SalonRed"
C, M, A = "M_Copper", "M_MarbleWhite", "M_SalonSlideAmber"
GL = "M_Glass"
FID = "winter_garden"
CX = -15.65


def v(x, y, z):
    return Vector((x, y, z))


class WinterGarden(ServiceRoom):
    def write_scene(self):
        super().write_scene()
        path = Path(K.SCENE_DIR) / (FID + ".tscn")
        scene = path.read_text(encoding="utf8").replace("rooms/winter_garden.glb",
                                                        "rooms/winter_garden/winter_garden.glb")
        data = glb_data(Path(K.GLB_DIR) / (FID + ".glb"))
        count = triangles(data)

        # Keep default receivers and shell decals as in Games.
        def layers(asset, root):
            lines = []
            def walk(i, parent):
                node = asset["nodes"][i]
                name = node["name"]
                if "mesh" in node and not name.endswith("-colonly"):
                    mask = 1 | (0 if name.endswith('_Window_Glass') else MASK) | (K.SHELL_LAYER if name.endswith("_Shell") else 0)
                    lines.append(f'[node name="{name}" parent="{parent}"]\nlayers = {mask}\n{LAMP_GLASS if name == "Glow" else ""}')
                for child in node.get("children", []):
                    walk(child, parent + "/" + name)
            for i in asset["scenes"][0]["nodes"]:
                walk(i, root)
            return "\n".join(lines)

        scene += "\n" + layers(data, "Model")
        for slot, prop, _, bare in self.props:
            asset = glb_data(Path(K.PROPS_DIR) / prop / (prop + ".glb"))
            count += triangles(asset)
            scene += "\n" + layers(asset, f"PropSlots/{slot}/Prop" + ("" if bare else "/Model"))
        scene = scene.replace('id="room"]\n', 'id="room"]\n\n' + LAMP_GLASS_RESOURCE, 1)
        path.write_text(scene, encoding="utf8", newline="\n")
        shadows = sum(l["shadow"] for l in self.lights)
        print("Winter total", count, "model", triangles(data), "props", len(self.props),
              "lamps", len(self.lights), "shadows", shadows)
        assert count < 105000 and len(self.lights) <= 6 and shadows <= 1
        assert all(l["cull"] & ~1 == MASK for l in self.lights)

    def write_import(self, glb, mats):
        for mat in mats:
            assert (Path(K.GLB_DIR).parent / "materials" / (mat + ".tres")).is_file(), mat
        super().write_import(glb, mats)


def hoop(m, p, u, t, r, wire, mat=B, n=32):
    m.pipe([p + r*(u*cos(tau*i/n) + t*sin(tau*i/n)) for i in range(n+1)], wire, mat, 6)


def bench(room, m, x, y, a, b, h, top=W):
    m.chamfer_box((x-a,y-b,h-.058), (x+a,y+b,h), top, .009)
    m.box((x-a+.033,y-b+.033,h-.167), (x+a-.033,y+b-.033,h-.053), W, skip=("+z",))
    m.box((x-a+.028,y-b+.028,h-.146), (x+a-.028,y+b-.028,h-.137), B)
    for i in (-1,1):
        for j in (-1,1):
            m.lathe([(.042,.002),(.044,.027),(.032,.056),(.033,.145),(.05,.17),
                     (.047,.21),(.026,.277),(.046,h-.32),(.054,h-.295),(.042,h-.27),
                     (.043,h-.16)], (x+i*(a-.084),y+j*(b-.084),0), D, 10)
    m.chamfer_box((x-a+.055,y-b+.055,.166),(x+a-.055,y+b-.055,.199), W, .006)
    room.solid((x-a,y-b,0),(x+a,y+b,h))


def specimen(m, p, u, t, kind, scale, silhouette):
    # Same three specimens on the section strip and the revolving cards.
    def point(x, z):
        return p + scale*(x*u + z*t)
    def width(f):
        return (.058, .086, .035)[kind] * sin(pi*f)**(.78,.56,.92)[kind] * (1.35-.7*f)
    if silhouette:
        pts = [point(side*width(i/16), -.115+.255*i/16)
               for side in (1,-1) for i in (range(17) if side==1 else range(15,0,-1))]
        m.face(pts, "M_LeatherGreen", facing=u.cross(t))
        m.cylinder(point(0,-.155),point(0,-.105),.005*scale,G,6)
        return
    m.cylinder(point(0,-.15),point(0,.13),.004*scale,B,6)
    for side in (-1,1):
        for i in range(1,(6,5,4)[kind]):
            f = i/(6,5,4)[kind]
            m.cylinder(point(0,-.115+.255*(f-(.092,.14,.165)[kind])),
                       point(side*width(f)*.91,-.115+.255*f),.0025*scale,B,5)


def rack(room):
    m = K.Mesh("Winter_Herbarium")
    y = 15.49
    bench(room,m,CX,15.57,.774,.29,.925,M)
    for s in (-1,1):
        x = CX+s*.704
        m.lathe([(.063,0),(.063,.03),(.035,.067),(.031,.518),(.046,.54),
                 (.033,.565),(.042,.588),(.027,.626),(0,.65)],(x,y,.924),W,14)
    m.chamfer_box((CX-.735,y-.086,.926),(CX+.735,y+.086,1.005),D,.009)
    m.chamfer_box((CX-.718,y-.039,1.455),(CX+.718,y+.039,1.5),W,.006)
    for i, steps in enumerate((1,3,2)):
        x = CX+(i-1)*.45
        p = v(x,y,1.23)
        m.cylinder(p-Z*.234,p+Z*.235,.019,D,10)
        m.cylinder(p-Y*.014,p-Y*.032,.214,W,40)
        m.cylinder(p-Y*.028,p-Y*.035,.194,"M_PaperWrap",40)
        specimen(m,p-Y*.037,X,Z,i,1,True)
        for j in range(4):
            a = j*pi/2
            q = p + .204*(X*sin(a)-Z*cos(a))
            m.cylinder(q-Y*.03,q-Y*.038,.009,B if not j else D,8)
        pivot = p-Y*.043
        disc = K.Mesh("Winter_Card_"+str(i+1), pivot)
        hoop(disc,pivot,X,Z,.181,.006)
        disc.face([pivot+.18*(X*cos(tau*j/40)+Z*sin(tau*j/40)) for j in range(40)],GL,facing=-Y)
        specimen(disc,pivot-Y*.006,X,Z,i,1,False)
        disc.cylinder(pivot+Y*.004,pivot-Y*.028,.014,B,12)
        disc.cylinder(pivot-Z*.173,pivot-Z*.207,.006,B,8)
        disc.cylinder(pivot-Z*.201,pivot-Z*.201-Y*.032,.012,R,10)
        ob = disc.finish()
        for turn in range(4):
            ob.rotation_euler.y = (steps+turn)*pi/2
            aligned = (ob.rotation_euler.to_matrix() @ Z - Z).length < .001
            assert aligned == (turn == (4-steps)%4)
        ob.rotation_euler.y = steps*pi/2
    m.finish()
    room.solid((CX-.75,y-.093,.925),(CX+.75,y+.09,1.53))
    room.spot("winter_garden_leaves",(CX,y-.05,1.23),(CX,14.47),(CX,14.68,1.37))


def main():
    K.reset()
    K.MATS.clear()
    K.GLB_DIR = str(HERE.parents[2] / "game/art/rooms" / FID)
    room = WinterGarden(FID,"WinterGarden")
    rack(room)
    shell(room)
    stage(room)
    pump(room)
    flower(room)
    planting(room)
    lighting(room)
    tending(room)
    cuttings()
    room.export()
    return room


def aperture(m, panes, w, o, door):
    s, a, h = o.s, o.a, o.zs
    for mesh, off, mat in ((panes,-.153,GL),(m,-.104,"M_LatticeOpen")):
        mesh.face([w.at(u,z,off) for u,z in o.outline()], mat, facing=w.n)
    # Radiating muntins echo the palm above the cards.
    for u,z in o.arch()[3:-1:3]:
        m.cylinder(w.at(s,h,-.043),w.at(u,z,-.043),.012,W)
    m.cylinder(w.at(s,h,-.07),w.at(s,h,.026),.085,W,20)
    m.cylinder(w.at(s,h,.023),w.at(s,h,.033),.047,B,16)
    for z in (h-.05, o.zb+.046, 1.72):
        K.wall_box(m,w,s-a+.003,s+a-.003,z-.04,z+.04,-.086,.022,W)
        K.wall_box(m,w,s-a+.005,s+a-.005,z-.004,z+.004,.018,.025,B)
    for j in (-1,0,1):
        u = s+(a-.031)*j
        K.wall_box(m,w,u-.029,u+.029,o.zb+.019,h-.017,-.078,.015,W)
        K.wall_box(m,w,u-.005,u+.005,o.zb+.021,h-.021,.011,.019,G)
    if door:
        for j in (-1,1):
            u = s+j*.245
            K.wall_box(m,w,u-.237,u+.237,.003,.74,-.094,.03,W)
            K.raised_panel(m,w,u-.187,u+.187,.08,.68,D)
            K.wall_box(m,w,u-.235,u+.235,.746,.788,-.073,.047,W)
        K.wall_box(m,w,s-.041,s+.041,.007,h-.021,.028,.062,D)
        K.wall_box(m,w,s-.206,s+.186,1.05,1.105,.064,.083,B)
        for j in (-1,1):
            K.wall_box(m,w,s+j*.104-.022,s+j*.104+.022,1.024,1.13,.012,.09,"M_Iron")
    else:
        K.wall_box(m,w,s-a-.092,s+a+.092,.536,.608,-.137,.116,M)


def shell(room):
    x0,y0,x1,y1 = ROOM.rect
    h = ROOM.height
    assert (ROOM.rect, h, ROOM.z) == ((-17.5,10,-13.8,16),4.6,0)
    assert (JIB.at,JIB.width,JIB.height) == ((-15.9,9.75),.9,2.3)
    assert (OUT.at,OUT.width,OUT.height) == ((-17.8,13),1,2.6)
    assert sorted((e.face,e.at,e.width) for e in OPENINGS) == [
        ("N",CX,1.6),("W",11.6,.9),("W",13,1),("W",14.4,.9)]
    sh, trim, panes, ceil = [K.Mesh("WinterGarden_"+n) for n in
                             ("Shell","Joinery","Window_Glass","Ceiling")]
    for side,w in K.room_walls(ROOM.rect).items():
        ops, gaps = [], []
        if side == "s":
            o = K.Opening(w.s_of(*JIB.at),JIB.width/2,0,JIB.height,y0-JIB.at[1])
            ops.append(o)
            gaps.append((o.s-o.a,o.s+o.a,o.zs))
        for e in OPENINGS:
            if e.face.lower() != side:
                continue
            assert e.light == "real" and e.shutters == "none"
            u = w.s_of(*e.blender[:2])
            o = K.Opening(u,e.width/2,e.sill,e.spring,.16,e.head,e.rise)
            assert abs(o.apex()-e.apex)<.0001
            assert (w.at(u,e.sill,-e.depth)-v(*e.blender[:2],e.sill)).length < .0001
            if e.kind == "door":
                assert abs(u-w.s_of(*OUT.at))<.0001 and abs(o.apex()-OUT.height)<.0001
            ops.append(o)
            aperture(trim,panes,w,o,e.kind=="door")
        K.wall_collision(room,w,h,gaps)
        K.build_wall(sh,w,0,h,ops,"M_Damask",W)
        for o in ops:
            K.architrave(trim,w,o,.096,.046,W)
            if o.zb:
                millwork(trim,w,o.s-o.a-.095,o.s+o.a+.095,
                         [(.001,.055,D),(.128,.055,W),(.16,.03,D),(.535,.03,W)])
        for l,r in K.spans_without(w,0,w.length,ops,pad=.097):
            millwork(trim,w,l,r,[(.001,.057,D),(.158,.057,D),(.19,.03,W),(.901,.03,W),
                                 (.93,.063,D),(.982,.063,W),(.993,.055,B),(1,.001,W)])
            n = round((r-l)/.72)
            for i in range(n):
                K.raised_panel(trim,w,l+i*(r-l)/n+.058,l+(i+1)*(r-l)/n-.058,.25,.85,W)
        millwork(trim,w,0,w.length,[(2.96,0,W),(2.985,.044,W),(3.03,.044,W),(3.04,.012,B),
                                  (3.99,.012,G),(4.02,.057,W),(4.066,.057,B),(4.08,.033,D),
                                  (4.31,.033,"M_GiltFrieze"),(4.326,.073,B),(4.42,.073,W),
                                  (4.49,.172,D),(h,.172,W)])
    sh.face([(x0,y0,0),(x1,y0,0),(x1,y1,0),(x0,y1,0)],"M_Parquet",facing=Z)
    ceil.face([(x0,y0,h),(x1,y0,h),(x1,y1,h),(x0,y1,h)],"M_PaintedCeiling",
              facing=-Z,uvs=[(0,0),(1,0),(1,2),(0,2)])
    for y in (11.23,14.77):
        ceil.box((x0+.166,y-.069,h-.133),(x1-.166,y+.069,h),D,skip=("+z",))
        ceil.box((x0+.173,y-.043,h-.14),(x1-.173,y+.043,h-.131),W)
    room.solid((x0,y0,-.15),(x1,y1,0))
    l, r = JIB.at[0]-.45,JIB.at[0]+.45
    sh.face([(l,9.75,0),(r,9.75,0),(r,10,0),(l,10,0)],M,facing=Z)
    room.solid((l,9.75,-.13),(r,10,0))
    for mesh in (sh,trim,panes,ceil):
        mesh.finish()
    for x,y in ((-15.91,10.6),(-16.18,11.64),(-14.99,13.22),(-15.74,14.66)):
        room.decal("decal_scuff.png",(x,y,0),Z,(.84,.62),depth=.09,alpha=.69,up=(0,1,0))
    room.decal("decal_grime.png",(-13.816,13.1,1.69),(-1,0,0),(1.8,1.45),alpha=.48)


def stage(room):
    x,y,z = -17.14,11.6,.954
    m = K.Mesh("Winter_SectionStage")
    bench(room,m,x+.021,y,.276,.565,z)
    m.chamfer_box((x-.185,y-.473,z+.001),(x+.185,y+.473,z+.038),G,.007)
    m.chamfer_box((x-.107,y-.432,z+.039),(x+.107,y+.432,z+.048),I,.003)
    for s in (-1,1):
        m.cylinder((x+s*.118,y-.428,z+.068),(x+s*.118,y+.428,z+.068),.008,B,10)
        for j in (-1,1):
            a,b = x+s*.118,y+j*.426
            m.box((a-.015,b-.012,z+.035),(a+.015,b+.012,z+.09),B)
    # Fixed target on the optical axis. Only the broad specimen fills it.
    specimen(m,v(x,y,z+.05),-Y,-X,1,.55,True)
    p = v(x,y-.16,z+.063)
    slide = K.Mesh("Winter_Sections",p)
    slide.box(p-v(.094,.24,.004),p+v(.094,.24,.004),GL)
    for s in (-1,1):
        slide.box(p+v(s*.098-.006,-.242,-.008),p+v(s*.098+.006,.242,.009),D)
    for j in range(4):
        q = p+Y*((j-1.5)*.16)
        slide.box(q-v(.096,.004,.006),q+v(.096,.004,.006),B)
    for i in range(3):
        specimen(slide,p+Y*((i-1)*.16)+Z*.008,-Y,-X,i,.55,False)
    slide.cylinder(p+X*.099,p+X*.099+Z*.03,.009,B,10)
    slide.cylinder(p+X*.099+Z*.03,p+X*.16+Z*.03,.009,B,10)
    slide.cylinder(p+X*.152+Z*.03,p+X*.17+Z*.03,.021,R,14)
    slide.finish()
    # Library lens_window's articulated arm and double convex glass, on a new foot.
    foot = v(x+.13,y-.36,z+.037)
    arm = K.Mesh("Winter_LensArm",foot)
    arm.lathe([(0,0),(.028,0),(.028,.01),(.012,.018),(.008,.03),(.008,.25),
               (.014,.258),(.014,.275),(0,.285)],foot,B,12)
    c = foot+v(-.13,.36,.235)
    arm.pipe([foot+Z*.262,foot+v(-.02,.10,.285),foot+v(-.07,.19,.27),
              c+(foot+Z*.262-c).normalized()*.095],.006,B,6)
    n = v(.12,-.05,1).normalized()
    u = (X-n*n.x).normalized()
    t = n.cross(u)
    hoop(arm,c,u,t,.093,.007,B,24)
    rim = [c+.093*(u*cos(tau*i/24)+t*sin(tau*i/24)) for i in range(25)]
    for s in (-1,1):
        for a,b in zip(rim,rim[1:]):
            arm.face([c+n*.011*s,a,b],GL,facing=n*s,smooth=True)
    arm.finish()
    m.finish()
    room.spot("winter_garden_slide",(x,y,z+.08),(-16.21,y),(x+.18,y,1.63))


def pump(room):
    # Open travelling case; valve arrows and bead are on different depth planes.
    x,y,h = -14.64,10.45,.872
    m = K.Mesh("Winter_TravellingCase")
    bench(room,m,x,y,.619,.323,h)
    m.chamfer_box((x-.54,y-.242,h+.001),(x+.54,y+.242,h+.103),"M_Leather",.013)
    m.chamfer_box((x-.51,y-.217,h+.098),(x+.51,y+.217,h+.114),G,.006)
    for s in (-1,1):
        a = x+s*.408
        m.chamfer_box((a-.043,y+.231,h+.036),(a+.043,y+.253,h+.11),B,.004)
        m.cylinder((a-.048,y-.219,h+.112),(a+.048,y-.219,h+.112),.012,B,12)
    m.pipe([v(x+i,y+j,h+.054) for i,j in ((-.094,.238),(-.085,.31),(.085,.31),(.094,.238))],.012,D)
    lid = K.Mesh("Winter_CaseLid",(x,y-.219,h+.112))
    lid.chamfer_box((x-.537,y-.241,h+.111),(x+.537,y-.19,h+.593),"M_Leather",.011)
    lid.box((x-.5,y-.193,h+.144),(x+.5,y-.184,h+.557),G,skip=("-y",))
    for i in (-1,1):
        lid.box((x-.492,y-.186,h+.35+i*.192),(x+.492,y-.181,h+.355+i*.192),B)
    # The lining and diagram swing together.
    # The large leaf on the lining carries the direction clue.
    p = v(x,y-.177,h+.455)
    specimen(lid,p,Z,-X,1,1.18,True)
    specimen(lid,p+Y*.006,Z,-X,1,1.18,False)
    for s in (-1,1):
        lid.cylinder(p-X*s*.186,p-X*s*.38,.004,B)
    lid.finish()
    z = h+.245
    p = v(x,y+.008,z)
    m.cylinder(p-X*.408,p+X*.279,.034,GL,24)
    for i in (-1,1):
        q = p+X*(.337*i-.065)
        m.cylinder(q-Z*.137,q,.017,B)
        m.cylinder(q-X*.018,q+X*.018,.046,C,16)
    bulb = K.Mesh("Winter_Bulb",p+X*.275)
    bulb.lathe([(.022,0),(.022,.027),(.059,.053),(.076,.104),(.068,.149),
                (.046,.174),(0,.192)],p+X*.275,"M_Leather",22,axis="x")
    bulb.finish()
    bead = K.Mesh("Winter_Bead",p+X*.226)
    bead.lathe([(.022*sin(pi*i/10),-.022*cos(pi*i/10)) for i in range(11)],p+X*.226,A,16)
    bead.finish()
    for i in range(3):
        q = p+X*(.145-.18*i)+Y*.048
        m.cylinder(q-Y*.047,q+Y*.003,.008,B)
        valve = K.Mesh("Winter_Valve_"+str(i+1),q)
        valve.cylinder(q,q+Y*.016,.068,D,24)
        hoop(valve,q+Y*.017,X,Z,.061,.004,B,20)
        valve.face([q+Y*.018+X*a+Z*b for a,b in ((.041,.014),(-.006,.014),(-.006,.036),
                    (-.049,0),(-.006,-.036),(-.006,-.014),(.041,-.014))],I,facing=Y)
        valve.cylinder(q+X*.043+Y*.012,q+X*.043+Y*.033,.009,R)
        valve.finish().rotation_euler.y = pi if i!=1 else 0
    m.finish()
    room.solid((x-.54,y-.241,h),(x+.54,y+.241,z+.11))
    room.spot("winter_garden_valves",p,(-15.207,11.44),(x-.196,11.15,1.47))


def flower(room):
    x,y,h = -14.225,13.22,.944
    m = K.Mesh("Winter_FlowerRest")
    bench(room,m,x,y,.333,1.177,h,M)
    # Three turned sockets, with brass depth steps on the main spindle.
    p = v(x+.057,y,1.36)
    def rest(q,r):
        a,b,c = q
        m.lathe([(r,h+.001),(r,h+.026),(.064,h+.047),(.028,h+.074),
                 (.014,c-.062),(.026,c-.035),(.024,c)],(a,b,0),W,14)
        m.cylinder(q+X*.025,q-X*.034,.043,B,16)
    rest(p,.175)
    m.cylinder(p,p-X*.224,.011,B,12)
    # A sectioned bloom with differently cupped, ribbed whorls.
    for i,(name,mat,r,n,off) in enumerate((("Sepals",G,.328,7,0),("Petals",R,.255,9,.525),
                                            ("Crown",I,.141,11,-.434))):
        q = p+v(-.052,off,0 if not i else (-.103 if i==1 else -.164))
        if i:
            rest(q+X*.052,.112)
        part = K.Mesh("Winter_"+name,q)
        part.lathe([(.013,-.023),(.048,-.023),(.055,.002),(.048,.023),(.013,.023),(.013,-.023)],
                   q,B,18,axis="x")
        for j in range(n):
            angle = (j+.5)*tau/n
            u = Y*cos(angle)+Z*sin(angle)
            t = Z*cos(angle)-Y*sin(angle)
            def blade(a,b):
                w = r*sin(pi/n)*sin(.02+3.098*a)**.68
                return q+u*(.044+(r-.044)*a)+t*w*b-X*(.006+.042*a*a+.017*b*b*sin(a*pi))
            for k in range(7):
                for l in (-1,1):
                    pts = [blade(a/7,b) for a,b in ((k,0),(k,l),(k+1,l),(k+1,0))]
                    part.face(pts,mat,facing=-X)
                    part.face([pt+X*.004 for pt in pts],mat,facing=X)
                    part.face([pts[1],pts[2],pts[2]+X*.004,pts[1]+X*.004],mat,facing=t*l)
            part.pipe([blade(a/7,0)-X*.001 for a in range(7)],.0027,B,4)
        if i==2:
            for j in range(9):
                u = Y*cos(j*tau/9)+Z*sin(j*tau/9)
                tip = q+u*.064-X*.077
                part.cylinder(q+u*.026,tip,.003,B,6)
                part.cylinder(tip,tip-X*.017,.009,A,8)
        part.finish()
    room.slot("banker_lamp",(x,y-.882,h+.001),front=(-1,.3),scale=1.29,lamp=True)
    for j in range(2):
        room.slot(("pantry_jar_white","pantry_jar_stoneware")[j],
                  (x+.196-.012*j,y+.80+.17*j,h+.001),front=(-1,.38-j*.72),scale=.8,lamp=True)
    room.marker("Placeholders","Placeholder_WinterGarden_Tags",(x,y+.98,1.09),
                needs="Leave the specimen tags blank")
    m.finish()
    room.solid((x-.22,y-.567,h),(x+.193,y+.76,1.58))
    room.spot("winter_garden_flower",p-X*.083,(-15.34,y),(-15.04,y+.006,1.47))


def pot(m, p, r, mat="M_Clay"):
    # Unglazed feet and broad rolled lips; soil stays below the rim.
    m.lathe([(r*a,r*b) for a,b in ((.62,.01),(.66,.09),(.61,.14),(.91,1.01),
              (1,1.03),(1,1.18),(.88,1.19),(.82,.96))],p,mat,18)
    m.lathe([(.91*r,.98*r),(.92*r,1.009*r)],p,"M_ClayDamp",18)
    m.lathe([(.86*r,1.06*r),(.001*r,1.074*r)],p,D,18)
    return p+Z*r*1.06


def palm(m, p, r, height, count, seed):
    # Folding, arching fronds, with unequal leaflets and a pale midrib.
    rng = random.Random(seed)
    root = pot(m,p,r)
    for i in range(count):
        a = i*2.4+seed
        u,t = v(cos(a),sin(a),0),v(-sin(a),cos(a),0)
        f = i/count
        reach = r*(2.12-1.06*f)
        rise = height*(.55+.45*f)
        def stem(s):
            return root + u*reach*(.06+.94*s**1.65) + Z*rise*(1.48*s-(.85-.42*f)*s*s)
        m.pipe([stem(j/10) for j in range(11)],.006 if r>.17 else .003,"M_Greens",5)
        for j in range(9):
            for side in (-1,1):
                s = .38+j*.069+side*.009
                mid = stem(s)
                span = r*rng.uniform(.73,1.12)*(1.43-s)
                tip = mid + (side*t+u*.45)*span + Z*(rise*.074-span*.62)
                bend = mid.lerp(tip,.51)+Z*span*.24
                mat = rng.choice(("M_Greens","M_PaintGreen","M_Greens"))
                for k in (-1,1):
                    edge = bend+k*(stem(s+.04)-mid)*.84-Z*.013
                    for pts in ([mid,edge,bend], [bend,edge,tip]):
                        m.face(pts,mat,facing=Z)
                        m.face([pt-Z*.0018 for pt in pts],mat,facing=-Z)


def planting(room):
    m = K.Mesh("Winter_Planting")
    for x,y,r,h,n,seed in ((-16.918,15.44,.262,2.75,14,3),
                           (-17.061,13.91,.162,1.21,8,2),(-14.29,14.87,.2,2.15,11,5),
                           (-14.21,10.45,.2,1.86,10,7)):
        palm(m,v(x,y,0),r,h,n,seed)
        room.solid((x-r,y-r,0),(x+r,y+r,h*.66))
    for x,y,sz,a in ((-14.34,15.49,1.04,.5),(-17.04,10.54,.91,1.7),
                     (-17.035,14.697,.96,2.4)):
        room.slot("rubber_plant",(x,y,.001),front=(cos(a),sin(a)),scale=sz,lamp=True)
        room.solid((x-.24*sz,y-.24*sz,0),(x+.24*sz,y+.24*sz,sz*1.28))
    # A small table by the apron, where a visitor sets things down.
    room.slot("tripod_table",(-14.2,11.5,.001))
    room.solid((-14.5,11.2,0),(-13.9,11.8,.64))
    # One moved up onto a marble stand, with two empty pots waiting below.
    x,y = -17.073,12.573
    room.slot("marble_side_table",(x,y,.001))
    room.slot("rubber_plant",(x,y,.647),scale=.73,front=(1,-.43),lamp=True)
    room.solid((x-.158,y-.158,.645),(x+.158,y+.158,1.52))
    pot(m,v(-15.289,15.54,.202),.127)
    for x,y,seed in ((-16.873,14.25,9),(-14.366,15.367,13),(-14.201,11.164,18),(-17.02,13.0,24)):
        p = v(x,y,2.21 if seed!=13 else 2.373)
        palm(m,p,.154,.79,8,seed)
        m.lathe([(.001,0),(.126,.005),(.134,.036)],p,C,16)
        for j in range(3):
            a = tau*j/3
            u = v(cos(a),sin(a),0)
            m.pipe([p+u*.124,p+u*.158+Z*.198,p+Z*.788],.006,"M_Rope",5)
        m.cylinder(p+Z*.78,v(x,y,4.599),.007,B)
        hoop(m,p+Z*.8,X,Z,.039,.008,C,12)
    m.finish()


def lighting(room):
    m = K.Mesh("Winter_Pendant")
    p = v(CX,12.994,2.63)
    m.lathe([(.009,.38),(.009,1.783),(.041,1.814),(.068,1.89),(.168,1.94),(.166,1.969)],p,B,16)
    m.lathe([(0,0),(.102,.031),(.181,.12),(.188,.288),(.104,.381),(.023,.395)],p,"M_EnamelLit",12)
    for i in range(12):
        u = X*cos(tau*i/12)+Y*sin(tau*i/12)
        m.pipe([p+u*r+Z*z for r,z in ((.04,0),(.117,.037),(.188,.12),(.196,.288),
                                       (.109,.387),(.04,.409))],.009,B)
    for z,r in ((.002,.055),(.119,.19),(.289,.198),(.381,.115)):
        hoop(m,p+Z*z,X,Y,r,.013,C,12)
    m.lathe([(0,-.102),(.037,-.072),(.021,-.039),(.054,-.02),(.049,.019)],p,B,12)
    m.finish()
    room.light("Pendant",p-Z*.156,"spot",energy=3.7,rng=4.6,angle=72,shadow=True,
               color=(1,.82,.6),specular=.12,size=.116,cull=MASK|1)
    room.light("Globe",p+Z*.143,energy=3,rng=5.6,color=(1,.86,.68),specular=.05,fog=.2,cull=MASK)
    room.light("Reading",(-14.58,12.46,1.361),energy=1.2,rng=3.2,color=(1,.82,.55),specular=.1,cull=MASK)
    room.light("Arch",(CX,15.883,1.973),energy=1.6,rng=3.37,color=(.46,.702,1),specular=.08,cull=MASK)
    room.light("Sill",(-17.381,11.618,1.702),energy=1.48,rng=3.24,color=(.48,.683,1),specular=.08,cull=MASK)
    room.light("Reflected",(-15.104,11.41,2.174),energy=.8,rng=3.8,color=(1,.83,.64),specular=0,fog=0,cull=MASK)


def tending(room):
    m = K.Mesh("Winter_Tending")
    # A worn strip down the walk; edges sit above the parquet.
    m.face([(-16.406,11.13,.004),(-15.147,11.162,.004),(-15.235,14.874,.004),
            (-16.494,14.842,.004)],"M_Runner",facing=Z,uvs=[(0,0),(1,0),(1,3),(0,3)])
    # Watering can tucked under the east bench.
    p = v(-14.255,13.32,.201)
    m.lathe([(.114,0),(.13,.017),(.134,.19),(.123,.223),(.079,.239),
             (.078,.254),(.069,.253),(.067,.221)],p,C,22)
    for z in (.026,.179,.196):
        hoop(m,p+Z*z,X,Y,.133,.005,B,22)
    m.pipe([p+Y*.11+Z*.173,p+Y*.156+Z*.312,p+Y*.076+Z*.384,
            p-Y*.086+Z*.384,p-Y*.154+Z*.331,p-Y*.123+Z*.143],.015,C,8)
    m.cylinder(p+Y*.082+Z*.063,p+Y*.37+Z*.262,.023,C,12)
    m.cylinder(p+Y*.361+Z*.256,p+Y*.391+Z*.276,.052,B,14)
    for i,r in enumerate((.116,.101,.081)):
        pot(m,v(-14.247,12.721,.202+i*.085),r)
    # Pressed specimens hung to dry, the broad one newly unclipped at one corner.
    x = -13.917
    m.cylinder((x,12.12,2.465),(x,14.23,2.465),.018,B,12)
    for y in (12.181,14.17):
        m.cylinder((x-.026,y,2.465),(x+.124,y,2.465),.026,D,12)
    for i,y in enumerate((12.535,13.196,13.787)):
        p = v(x-.011,y,1.997-.056*i)
        u = -Y*cos(i*.037)-Z*sin(i*.037)
        t = u.cross(X)
        m.face([p+u*a+t*b for a,b in ((-.224,-.293),(.224,-.293),(.224,.293),(-.224,.293))],
               "M_PaperWrap",facing=-X)
        specimen(m,p-X*.003,u,t,i,1.644,True)
        specimen(m,p-X*.011,u,t,i,1.644,False)
        for j in (-1,1):
            a = p+u*.164*j+t*.277
            m.cylinder(a,v(x,a.y,2.466),.0035,"M_Rope")
            m.cylinder(a-X*.009,a+X*.004,.019,B,10)
    # Hoop and tied twine on the shelf and a loose spray around the specimen rack.
    p = v(-14.432,12.679,.946)
    m.lathe([(.048,0),(.048,.015),(.029,.019),(.029,.141),(.048,.146),
             (.048,.157),(.015,.157),(.015,.124)],p,W,14)
    m.lathe([(.039,.016),(.042,.024),(.041,.113),(.03,.128)],p,"M_Rope",16)
    m.pipe([p+v(.04,0,.027),p+v(.052,-.041,.003),p+v(-.032,-.108,.003),
            p+v(-.124,-.098,-.002),p+v(-.131,-.09,-.165)],.003,"M_Rope")
    for i in range(2):
        p = v(-16.147+.416*i,15.574,.202)
        palm(m,p,.071,.38,6,14+i)
    m.finish()

def cuttings():
    m = K.Mesh("Winter_TrailingVines")
    rng = random.Random(11)

    def leaf(p,u,t,size,mat):
        # Shallow folded blades on alternate sides of each runner.
        n = u.cross(t).normalized()
        def blade(s,f):
            width = (sin(.014+3.11*f)**.59)*(.61-.41*f)
            return p+size*(t*f+u*(2*s-1)*width+n*(.14*sin(pi*f)-.118*abs(2*s-1)*width))
        for j in range(6):
            for k in range(2):
                face = [blade(a*.5,b/6) for a,b in ((k,j),(k+1,j),(k+1,j+1),(k,j+1))]
                m.face(face,mat,facing=n,smooth=True)
                m.face([q-n*.0013 for q in face],G,facing=-n)
        m.cylinder(p,blade(.5,.56)+n*.002,.0017,"M_Greens",4)

    for x,y,z,u,depth in ((-16.873,14.25,2.21,Y,1),(-14.366,15.367,2.373,X,.85),
                           (-14.201,11.164,2.21,Y,.89),(-17.02,13.0,2.21,Y,.7)):
        p = v(x,y,z)
        front = X if x < -16 else -Y if y>15 else -X
        for i in (-1,0,1):
            reach = (1 if i==1 else .7 if i==-1 else .431)*depth
            def stem(f):
                return p+Z*(.223-f*reach)+u*(.129*i+.067*sin(6*f+2*i)+i*.195*f)+front*(.204+.04*sin(7*f))
            m.pipe([p+Z*.15,stem(0)]+[stem(a/16) for a in range(1,17)],.0045,G,5)
            for j in range(9):
                f = (j+.16)/9
                t = (-Z+u*((-1)**j)*rng.uniform(.4,2)+front*.52).normalized()
                leaf(stem(f),t.cross(front).normalized(),t,(.186-.097*f)*rng.uniform(.81,1.25),
                     rng.choice(("M_Greens","M_Greens","M_PaintGreen")))
    for i in range(6):
        a = i*2.37
        leaf(v(-16.68+.093*cos(a),14.27+.382*sin(a),.005),
             v(cos(a),sin(a),0),v(-sin(a),cos(a),0),.117,"M_Greens" if i%2 else "M_Clay")
    m.finish()

    # Apron hanging by one tie on the peg rail, with a turned hem and narrow pocket.
    m = K.Mesh("Winter_Apron")
    m.chamfer_box((-13.874,10.82,1.878),(-13.797,11.877,1.994),W,.009)
    for i in range(4):
        y = 10.952+i*.266
        m.lathe([(.029,-.137),(.032,-.121),(.014,-.096),(.018,0)],(-13.871,y,1.939),B,10,
                axis="x",cap_bottom=True)
    def drape(s,t):
        a = (s-.5)*(.583-.296*t-.16*t**9)
        folds = .035*sin(19*s+1.7*t)+.018*sin(33*s-3*t)
        return v(-13.964+folds*(1-.55*t)-.036*t,11.233+a+.042*sin(4*t),
                 .584+1.16*t+.024*sin(10*s)*(1-t))
    m.sheet(drape,32,24,"M_DishCloth",flip=True)
    for t in (.018,.646,.968):
        m.pipe([drape(i/32,t)-X*.004 for i in range(33)],.006,"M_LinenAged",5)
    m.sheet(lambda s,t: drape(.22+.55*s,.267+.186*t)-X*(.008+.024*sin(pi*s)),
            16,8,"M_LinenAged",flip=True)
    m.pipe([drape(0,1),v(-13.983,11.192,1.922),v(-13.984,11.21,1.966),
            v(-13.986,11.241,1.949),drape(1,1)],.011,"M_LinenAged")
    for i in (-1,1):
        a = drape(.5+i*.49,.644)
        m.pipe([a,a+v(-.053,.071*i,-.119),a+v(.021,.065*i,-.491),
                a+v(.005,.119*i,-.57)],.009,"M_LinenAged")
    # A coil of garden twine on the next peg.
    for i in range(6):
        hoop(m,v(-13.912-.011*i,11.75,1.79),Y,Z,.171+.008*sin(i),.006,"M_Rope",20)
    m.pipe([v(-13.967,11.916,1.783),v(-13.967,11.904,1.531),
            v(-13.971,11.874,1.361)],.005,"M_Rope")
    m.finish()


if __name__ == "__main__":
    main()
