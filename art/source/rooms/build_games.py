"""Games bay above the vestibule. Run Blender -b --factory-startup -P art/source/rooms/build_games.py.

All coordinates in villa metres. Movable meshes are authored at their reset stops.
Local extra render layer 15 keeps the pendant out of the gallery and street.
"""
import json
import math
from pathlib import Path
import random
import struct
import sys

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "exterior")]
sys.dont_write_bytecode = True
import villa_kit as K
import villa_layout as L
import exterior_layout as E
from build_service_wing import ServiceRoom

ROOM = L.room("upper_south")
DOOR = next(d for d in L.doors_of(ROOM.key) if d.key == "gallery_south_landing")
WINDOWS = {o.face.lower(): o for o in E.OPENINGS if o.room == ROOM.key}
F, H = ROOM.z, ROOM.height
Y = -2.91
T = F + .743
MASK = 1 << 15  # render layer 16, this room's own (18 is the exterior's, which no indoor lamp may light)
PUZZLE = 1 << 20  # render layer 21, the puzzles' props (PuzzleProp). Not layer 1: a person walking by would have the lamp redraw its shadow in every frame
W, D, B, I = "M_WoodWarm", "M_Wood", "M_Brass", "M_PaintIvory"
GREEN, RED = "M_LeatherGreen", "M_Leather"
Z = K.Z
TAU = math.tau


def glb_data(path):
    with open(path, "rb") as f:
        f.seek(12)
        size, _ = struct.unpack("<II", f.read(8))
        return json.loads(f.read(size))


def triangles(data):
    return sum(data["accessors"][p["indices"]]["count"] // 3
               for m in data["meshes"] for p in m["primitives"])


class Games(ServiceRoom):
    def write_scene(self):
        super().write_scene()
        path = Path(K.SCENE_DIR) / "games.tscn"
        scene = path.read_text(encoding="utf8").replace("rooms/games.glb", "rooms/games/games.glb")
        scene = scene.replace('id="room"]\n', 'id="room"]\n\n[ext_resource type="Material" path="res://art/rooms/materials/M_BulbShaded.tres" id="bulb_shaded"]\n', 1)
        data = glb_data(Path(K.GLB_DIR) / "games.glb")
        count = triangles(data)

        # Preserve default lighting and the decal layer. Target the instance children by name.
        def layers(asset, root):
            lines = []
            def walk(index, parent):
                node = asset["nodes"][index]
                name = node["name"]
                if "mesh" in node and not name.endswith("-colonly"):
                    mask = 1 | MASK | (K.SHELL_LAYER if name.endswith("_Shell") else 0)
                    bulb = 'surface_material_override/4 = ExtResource("bulb_shaded")\n' if name == "Games_Pendant" else ""
                    lines.append(f'[node name="{name}" parent="{parent}"]\nlayers = {mask}\n{bulb}')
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
        print("Games total incl. props & collision", count, "lamps", len(self.lights), "shadows", shadows)
        assert count < 95000 and len(self.lights) <= 6 and shadows <= 1


def pin(m, x, y, z, r, mat=B):
    m.lathe([(r, 0), (r, .002), (r*.74, .004)], (x,y,z), mat, 12, cap_top=True)


def ring(m, x, y, z, a, b, mat=B, n=32):
    m.lathe([(b, z), (a, z)], (x,y,0), mat, n, smooth=False)


def star(m, x, y, z, r, mat, n=8):
    m.face([(x+math.cos(i*math.pi/n)*r*(.55 if i%2 else 1),
             y+math.sin(i*math.pi/n)*r*(.55 if i%2 else 1), z) for i in range(n*2)], mat, facing=Z)


def attach(m, parent):
    ob = m.finish()
    ob.parent = parent
    ob.location -= parent.location
    return ob


def triangle_leaf(room):
    # Left board opens like a book around +Y. Brass stops hold its face clear of the marquetry.
    x, z = -.362, T+.085
    leaf = K.Mesh("Games_Leaf", (0,Y,z+.019))
    leaf.chamfer_box((-.714,Y-.367,z-.031),(-.010,Y+.367,z),W,.006)
    leaf.box((x-.293,Y-.293,z-.002),(x+.293,Y+.293,z+.003),GREEN,skip=("-z",))
    for s in (-1,1):
        for t in (-1,1):
            pin(leaf,x+s*.312,Y+t*.312,z-.001,.012)
        leaf.box((x-.328,Y+s*.331-.003,z-.003),(x+.328,Y+s*.331+.003,z+.0015),B,skip=("-z",))
        leaf.box((x+s*.331-.003,Y-.328,z-.003),(x+s*.331+.003,Y+.328,z+.0015),B,skip=("-z",))
    leaf.cylinder((-.699,Y-.074,z+.006),(-.699,Y+.074,z+.006),.009,B,12)
    # The reverse shows the same star as the goal socket.
    for i_layer,(r,mat) in enumerate(((.233,B),(.211,D),(.151,I),(.132,RED))):
        points=[(x+r*(1 if i%2==0 else .56)*math.cos(i*math.pi/8),
                 Y+r*(1 if i%2==0 else .56)*math.sin(i*math.pi/8),z-.0318-.0009*i_layer)
                for i in range(16)]
        leaf.face(points,mat,facing=-Z)
    for s in (-1,1):
        for i in range(13):
            a=x+(i-6)*.043
            b=Y+s*.312
            leaf.face([(a-.02,b,z+.001),(a,b+.012,z+.001),(a+.02,b,z+.001),
                       (a,b-.012,z+.001)],D if i%2 else I,facing=Z)
    # Short lift, half-turn and settle. Each captive pivot bisects the long edge.
    parent = leaf.finish()
    parts = []
    for i,(s,t) in enumerate(((-1,-1),(1,-1),(1,1),(-1,1))):
        a, b = x+s*.122, Y+t*.122
        p = K.Mesh(f"Games_Triangle_{i}",(a,b,z+.005))
        k = -1 if i == 1 else 1
        corners = [(a+u*s*.117,b+v*t*.117,z+.005) for u,v in ((1,-1),(-1,1),(k,k))]
        p.prism(corners,Z,.009,I if i%2 else "M_Copper",B)
        pin(p,a,b,z+.013,.014)
        star(p,a+s*k*.061,b+t*k*.061,z+.015,.033,D)
        parts.append(attach(p,parent))
    # Verify the solved outline and hinge sweep, then put all pieces back at reset.
    for i,ob in enumerate(parts):
        ob.rotation_euler.z = 0 if i == 1 else math.pi
    bpy.context.view_layer.update()
    for ob in parts:
        for v in list(ob.data.vertices)[:6]:  # triangular faces, excluding the overhanging pin
            q = ob.matrix_world @ v.co
            assert abs(q.x-x)+abs(q.y-Y) < .245
    for angle in range(0,181,5):
        parent.rotation_euler.y = math.radians(angle)
        bpy.context.view_layer.update()
        for ob in [parent,*parts]:
            assert min((ob.matrix_world @ v.co).z for v in ob.data.vertices) > T+.05
    parent.rotation_euler.y = 0
    for ob in parts:
        ob.rotation_euler.z = 0
    room.spot("games_triangles",(x,Y,z+.014),(x,Y+1.09),(x,Y+.44,F+1.47),F)
    print("Triangle leaf: solved, swung and reset")


def millwork(m,w,l,r,profile):
    """Mitred strips, in section from bottom to top. No buried back faces."""
    for (z,a,_),(h,b,mat) in zip(profile,profile[1:]):
        def end(u,d):
            return d if u == 0 else u-d if u == w.length else u
        pts = [w.at(end(u,d),v,d) for u,v,d in ((l,z,a),(r,z,a),(r,h,b),(l,h,b))]
        uv = [(0,0),(r-l,0),(r-l,1),(0,1)] if mat == "M_GiltFrieze" else None
        m.face(pts,mat,facing=w.n*(h-z)+Z*(a-b),uvs=uv)
    for u,normal in ((l,-w.d),(r,w.d)):
        if u not in (0,w.length):
            m.face([w.at(u,profile[0][0],0)]+[w.at(u,z,a) for z,a,_ in profile],W,facing=normal)


def windows(m,panes,w,o,side):
    # Clear panes on a mesh of their own: the lamps leave it alone and the storm runs down it (VillaExterior).
    for mesh,depth,mat in ((panes,-.116,"M_Glass"),(m,-.086,"M_Mashrabiya" if side=="s" else "M_LatticeOpen")):
        mesh.face([w.at(u,h,depth) for u,h in o.outline()],mat,facing=w.n)
    # Inset arcades. Flat transom behind the row of cusps, turned spindles below.
    s,a = o.s,o.a
    n = 4 if side=="s" else 2
    pitch = 2*a/n
    high = 2.14 if side=="s" else 1.92
    for j in range(1,n):
        u = s-a+j*pitch
        K.wall_box(m,w,u-.036,u+.036,o.zb+.006,o.zs-.006,-.075,.016,W)
        K.wall_box(m,w,u-.009,u+.009,o.zb+.015,o.zs-.015,.014,.022,B)
    for i,z in enumerate((o.zb+.052,high,o.zs-.045)):
        K.wall_box(m,w,s-a+.003,s+a-.003,z-.04,z+.04,-.078,.035,W)
        K.wall_box(m,w,s-a+.009,s+a-.009,z-.006,z+.006,.030,.041,B)
    for j in range(n):
        c = s-a+(j+.5)*pitch
        arch = K.Opening(c,pitch/2-.041,o.zb+.094,high-pitch*.55,.04,"round")
        K.architrave(m,w,arch,.038,.029,W)
        if side=="s":
            for k in range(3):
                x = c+(k-1)*.228
                pts=[w.at(x+.104*math.cos(t*TAU/8),2.515+.172*math.sin(t*TAU/8),-.049) for t in range(8)]
                m.pipe(pts+[pts[0]],.013,B,6)
    if side=="s":
        K.wall_box(m,w,s-a-.029,s+a+.029,.003,.34,-.072,.059,D)
        for j in range(6):
            K.raised_panel(m,w,s-a+j*.6+.027,s-a+j*.6+.573,.033,.298,W,.059)
        K.wall_box(m,w,s-a-.046,s+a+.046,.336,.381,-.079,.089,W)
    else:
        K.wall_box(m,w,s-a-.077,s+a+.077,.756,.813,-.108,.12,"M_MarbleWhite")


def shell(room):
    x0,y0,x1,y1 = ROOM.rect
    assert (x1-x0,y1-y0,H,F)==(6,4.5,3.4,5.4)
    assert (DOOR.at,DOOR.width,DOOR.height)==((0,-.25),1.4,2.7)
    assert set(WINDOWS)==set("swe")
    sh,trim,glass,panes = [K.Mesh("Games_"+n) for n in ("Shell","Joinery","Screens","Window_Glass")]
    for side,w in K.room_walls(ROOM.rect,F).items():
        if side=="n":
            o=K.Opening(w.s_of(*DOOR.at),DOOR.width/2,0,DOOR.height,DOOR.at[1]-y1)
            K.wall_collision(room,w,H,[(o.s-o.a,o.s+o.a,o.zs)])
        else:
            e=WINDOWS[side]
            u=w.s_of(e.at,e.plane) if side=="s" else w.s_of(e.plane,e.at)
            o=K.Opening(u,e.width/2,e.sill-F,e.spring-F,.123,e.head)
            assert abs(o.apex()+F-e.apex)<.0001 and e.light=="real" and e.shutters=="none"
            assert abs(u-w.length/2)<.0001
            windows(glass,panes,w,o,side)
            K.wall_collision(room,w,H)
        K.build_wall(sh,w,0,H,[o],"M_Damask",W)
        K.architrave(trim,w,o,.10,.04,W)
        for l,r in K.spans_without(w,0,w.length,[o],pad=.101):
            millwork(trim,w,l,r,[(0,.059,W),(.20,.059,W),(.23,.030,W),(.95,.030,W),
                                 (.966,.065,W),(1.01,.065,W),(1.02,.047,B),(1.02,0,W)])
            n=round((r-l)/.81)
            for i in range(n):
                K.raised_panel(trim,w,l+i*(r-l)/n+.068,l+(i+1)*(r-l)/n-.068,.32,.87,W)
        millwork(trim,w,0,w.length,[(H-.45,0,W),(H-.439,.06,B),(H-.40,.052,B),
                                  (H-.395,.03,W),(H-.23,.03,"M_GiltFrieze"),(H-.22,.07,B),
                                  (H-.16,.07,B),(H-.16,.14,"M_Plaster"),(H-.08,.14,"M_Plaster"),
                                  (H-.065,.22,"M_Plaster"),(H,.22,"M_Plaster")])
    sh.face([(x0,y0,F),(x1,y0,F),(x1,y1,F),(x0,y1,F)],"M_Parquet",facing=Z)
    sh.face([(-.7,y1,F),(.7,y1,F),(.7,-.25,F),(-.7,-.25,F)],"M_MarbleWhite",facing=Z)
    ceil=K.Mesh("Games_Ceiling")
    ceil.face([(x0,y0,F+H),(x1,y0,F+H),(x1,y1,F+H),(x0,y1,F+H)],"M_Plaster",facing=-Z)
    room.solid((x0,y0,F-.15),(x1,y1,F))
    room.solid((-.7,y1,F-.13),(.7,-.25,F))
    for m in sh,trim,glass,panes,ceil:
        m.finish()


def pegs(room,m):
    x=-.362
    start={(-2,0),(-1,2),(0,1),(1,-1),(1,1),(1,2)}
    check=start.copy()
    for a,b in [((1,2),(1,0)),((1,-1),(1,1)),((1,1),(-1,1)),((-1,2),(-1,0)),((-2,0),(0,0))]:
        assert b not in check
        check.remove(a)
        check.remove(tuple((i+j)//2 for i,j in zip(a,b)))
        check.add(b)
    assert check=={(0,0)}
    m.chamfer_box((x-.294,Y-.294,T-.003),(x+.294,Y+.294,T+.005),RED)
    for j in range(-2,3):
        for i in range(-2,3):
            if abs(i)+abs(j)>3:
                continue
            a,b=x+.111*i,Y+.111*j
            ring(m,a,b,T+.006,.018,.026)
            pin(m,a,b,T+.0054,.017,D)
            if i==j==0:
                star(m,a,b,T+.010,.014,I)
                ring(m,a,b,T+.006,.031,.036,I)
            if (i,j) in start:
                peg=K.Mesh(f"Games_Peg_{i+2}_{j+2}",(a,b,T+.009))
                peg.lathe([(.013,0),(.025,.005),(.024,.01),(.011,.016),(.01,.02),
                           (.019,.026),(.016,.034),(.009,.038)],(a,b,T+.008),I,16,cap_top=True)
                pin(peg,a,b,T+.044,.007)
                peg.finish()
    room.spot("games_pegs",(x,Y,T+.025),(x,Y-1.09),(x,Y-.4,F+1.45),F)


def table(room):
    room.slot("low_table_inlaid",(0,Y,F+.009),scale=1.47)
    room.solid((-.79,Y-.46,F+.668),(.79,Y+.46,T+.105))
    m=K.Mesh("Games_Table")
    m.chamfer_box((-.789,Y-.459,T-.061),(.789,Y+.459,T),D,.012)
    for s in (-1,1):
        # Edge stop, catch and recessed brass pull on the peg side.
        m.chamfer_box((-.745,Y+s*.204-.103,T-.002),(-.718,Y+s*.204+.103,T+.052),W)
        m.chamfer_box((-.747,Y+s*.204-.101,T+.038),(-.717,Y+s*.204+.101,T+.043),B,.001)
        m.chamfer_box((-.768,Y+s*.307-.039,T-.012),(-.698,Y+s*.307+.039,T+.009),B)
        for j in range(19):
            a=(j-9)*.074
            h=T-.032
            b=Y+s*.46
            m.face([(a-.031,b,h),(a,b,h+.013),(a+.031,b,h),(a,b,h-.013)],
                   "M_WoodScrubbed" if j%2 else B,facing=(0,s,0))
    m.cylinder((-.752,Y-.082,T+.023),(-.752,Y+.082,T+.023),.012,B,12)
    for s in (-1,1):
        m.cylinder((-.752,Y+s*.069,T+.023),(-.719,Y+s*.069,T-.009),.01,B,12)
    # Paired stringing with chips along the frequently handled edges.
    rng=random.Random(610)
    for s in (-1,1):
        for offset,mat in ((.421,I),(.434,B)):
            a=Y+s*offset
            m.box((-.746,a-.003,T-.004),(.746,a+.003,T+.0015),mat,skip=("-z",))
        for i in range(48):
            a=-.728+i*.031+rng.uniform(-.004,.004)
            p=rng.uniform(.003,.011)
            b=Y+s*.448
            m.face([(a-p,b,T+.0005),(a+p,b,T+.0005),(a,b-s*rng.uniform(.004,.011),T+.0009)],
                   "M_WoodScrubbed",facing=Z)
        # Hinge barrels and raised end rails double as mechanical stops.
        m.cylinder((0,Y+s*.285,T+.104),(0,Y+s*.386,T+.104),.013,B,16)
        m.chamfer_box((-.012,Y+s*.378-.009,T-.002),(.012,Y+s*.378+.009,T+.106),B)
        m.chamfer_box((-.708,Y+s*.35-.015,T-.003),(-.026,Y+s*.35+.015,T+.053),D)
        m.chamfer_box((.027,Y+s*.35-.017,T-.004),(.708,Y+s*.35+.017,T+.122),W)
        for i in range(17):
            a=.055+i*.038
            pin(m,a,Y+s*.35,T+.121,.009,I if i%2 else B)
    # Sunburst of alternating veneers in the tray that receives the open lid.
    m.chamfer_box((.015,Y-.328,T-.002),(.711,Y+.328,T+.058),W,.009)
    for i in range(32):
        t=TAU*i/32
        m.face([(.362+r*math.cos(t+d),Y+r*math.sin(t+d),T+.0595)
                for r,d in ((.061,0),(.203,-.085),(.279,0),(.203,.085))],
               I if i%2 else D,facing=Z)
    for a,b in ((.054,.060),(.279,.283),(.293,.3)):
        ring(m,.362,Y,T+.060,a,b,B,64)
    star(m,.362,Y,T+.061,.05,I)
    pegs(room,m)
    m.finish()


def rack(room):
    x,y,z=-2.84,-2.75,F+.945
    plate=K.Mesh("Games_Rack",(x,y,z))
    plate.chamfer_box((x-.024,y-.362,z+.012),(x+.018,y+.362,z+.565),D,.009)
    plate.chamfer_box((x+.016,y-.309,z+.057),(x+.024,y+.309,z+.513),GREEN,.003)
    for s in (-1,1):
        plate.cylinder((x,y+s*.239,z),(x,y+s*.358,z),.019,B,16)
        plate.chamfer_box((x+.012,y+s*.332-.019,z+.042),(x+.044,y+s*.332+.019,z+.533),W)
    # The brass grid is behind the buttons. The captured stems move in both directions.
    for i in range(3):
        a=z+.135+.15*i
        plate.box((x+.021,y-.261,a-.006),(x+.026,y+.261,a+.006),B,skip=("-x",))
    for i in range(4):
        a=y-.225+.15*i
        plate.box((x+.022,a-.006,z+.104),(x+.027,a+.006,z+.466),B,skip=("-x",))
    parent=plate.finish()
    # Reset rows bottom up. Slide (1,0) up, then (3,1) down.
    rows=("AAB.","C.BC",".ACB")
    for j,row in enumerate(rows):
        for i,motif in enumerate(row):
            if motif==".":
                continue
            a,b=y-.225+i*.15,z+.135+j*.15
            tile=K.Mesh(f"Games_Tile_{motif}_{i}_{j}",(x+.032,a,b))
            tile.cylinder((x+.023,a,b),(x+.04,a,b),.015,B)
            tile.chamfer_box((x+.033,a-.069,b-.069),(x+.066,a+.069,b+.069),W,.006)
            n={"A":4,"B":12,"C":8}[motif]
            pts=[]
            for k in range(n*2):
                r=.054 if k%2==0 else (.038 if n==4 else .028)
                pts.append((x+.067,a+r*math.cos(k*math.pi/n),b+r*math.sin(k*math.pi/n)))
            tile.prism(pts,(1,0,0),.003,{"A":I,"B":"M_Copper","C":"M_PaintBlue"}[motif],B)
            tile.cylinder((x+.069,a,b),(x+.083,a,b),.011,B,12)
            attach(tile,parent)
    room.spot("games_rack",(x+.07,y,z+.285),(-1.61,y),(-2.16,y,F+1.4),F)


def knight(room,m):
    x,y,z=2.677,-2.75,F+.864
    m.chamfer_box((x-.209,y-.215,z-.031),(x+.209,y+.215,z),D,.008)
    path=[(0,0),(2,1),(4,0),(3,2),(1,3),(3,4),(4,2)]
    assert all((a-c)**2+(b-d)**2==5 for (a,b),(c,d) in zip(path,path[1:]))
    for j in range(5):
        for i in range(5):
            a,b=x+.074*(i-2),y+.074*(j-2)
            m.box((a-.036,b-.036,z-.002),(a+.036,b+.036,z+.003),I if (i+j)%2 else GREEN,skip=("-z",))
            if (i,j) in path:
                ring(m,a,b,z+.004,.018,.028,"M_Copper",16)
                pin(m,a,b,z+.004,.009,D)
    a,b=x-.148,y-.148
    piece=K.Mesh("Games_Knight",(a,b,z+.006))
    piece.lathe([(.027,.005),(.029,.009),(.019,.016),(.015,.025),(.022,.03),(.019,.035)],
                (a,b,z),B,18,cap_bottom=True,cap_top=True)
    neck=[(-.019,.032),(-.013,.055),(-.023,.081),(-.014,.108),(-.008,.098),(.006,.105),
          (.006,.091),(.033,.069),(.028,.057),(.007,.063),(.006,.051),(.018,.032)]
    piece.prism([(a-.011,b+u,z+h) for u,h in neck],(1,0,0),.022,I,B)
    piece.cylinder((a-.012,b+.003,z+.08),(a+.012,b+.003,z+.08),.003,D)
    piece.finish()
    room.spot("games_knight",(x,y,z+.04),(1.71,y),(2.198,y,F+1.39),F)


def sideboards(room):
    m=K.Mesh("Games_Cabinets")
    rng=random.Random(129)
    for s in (-1,1):
        room.slot("ballroom_chair",(s*2.543,-1.27+.135*s,F+.002),front=(-s,-.35+.18*s))
        x,y=s*2.683,-2.75
        m.chamfer_box((x-.259,y-.713,F+.136),(x+.259,y+.713,F+.782),W,.008)
        m.chamfer_box((x-.289,y-.751,F+.778),(x+.289,y+.751,F+.835),D,.013)
        for k in (-1,1):
            for t in (-1,1):
                m.lathe([(.044,.002),(.056,.026),(.028,.069),(.048,.103),(.049,.14)],
                        (x+.202*k,y+.648*t,F),W,12)
            a=y+.344*k
            for j in range(3):
                h=F+.259+j*.202
                m.chamfer_box((x-s*.257,a-.328,h-.092),(x-s*.28,a+.328,h+.092),D,.007)
                m.chamfer_box((x-s*.277,a-.297,h-.064),(x-s*.293,a+.297,h+.064),W,.006)
                knob=[(.033,0),(.033,.006),(.01,.01),(.01,.026),(.019,.029),(.017,.04)]
                if s>0:
                    knob=[(r,-u) for r,u in reversed(knob)]
                m.lathe(knob,(x-s*.292,a,h),B,12,axis="x",cap_top=s<0,cap_bottom=s>0)
        room.solid((s*(2.26 if s<0 else 2.36),y-.751,F),(s*2.98,y+.751,F+(.98 if s<0 else .87)))
        # Scuffed, slightly skewed stacks of shut game cases, no marks or labels.
        for t in (-1,1):
            h=F+.837
            for j in range({(-1,-1):3,(-1,1):1,(1,-1):2,(1,1):4}[s,t]):
                theta=rng.uniform(-.17,.17)
                c,d=math.cos(theta),math.sin(theta)
                a,b=x+rng.uniform(-.027,.018),y+t*.534+rng.uniform(-.02,.02)
                u,v=.17-j*.009,.123-j*.006
                mat=rng.choice([RED,GREEN,W,"M_JoineryDark"])
                def place(p,q,r):
                    return Vector((a+p*c-q*d,b+p*d+q*c,r))
                m.chamfer_box((-u,-v,h),(u,v,h+.063),mat,.005,at=place)
                m.chamfer_box((-u-.001,-v-.001,h+.044),(u+.001,v+.001,h+.05),B,.001,at=place)
                for k in (-1,1):
                    for l in (-1,1):
                        m.chamfer_box((k*u-.016,l*v-.015,h+.03),(k*u+.016,l*v+.015,h+.064),B,.003,
                                      at=lambda p,q,r:place(p-k*.013,q-l*.012,r))
                h+=.065
    for s in (-1,1):
        a=-2.75+s*.37
        m.chamfer_box((-2.87,a-.011,F+.832),(-2.81,a+.011,F+.951),W)
        m.cylinder((-2.84,a-.017,F+.945),(-2.84,a+.017,F+.945),.023,B,12)
        m.chamfer_box((-2.351,a-.013,F+.833),(-2.316,a+.013,F+.91),B)
    knight(room,m)
    rack(room)
    m.finish()


def cloth():
    m=K.Mesh("Games_Textiles")
    rng=random.Random(802)
    # Wavy selvedge and incomplete fringe on the old flatweave.
    def weave(s,t):
        x=(t-.5)*3.61
        y=(.5-s)*2.17
        return Vector((x+y*.036+.014*math.cos(s*23),Y+y-x*.036+.008*math.sin(t*27),
                       F+.006+.003*math.cos(19*s+12*t)))
    m.sheet(weave,18,30,"M_Khayamiya")
    for t in (0,1):
        for i in range(164):
            if rng.random()<.12:
                continue
            a=weave(i/164,t)
            b=a+Vector(((2*t-1)*rng.uniform(.019,.061),rng.uniform(-.014,.014),0))
            m.face([a,b,b+Vector((0,.004,0)),a+Vector((0,.008,0))],"M_LinenAged",facing=Z)
    # A folded dust cover left hanging off one seat.
    def cover(u,v):
        l=.296*u-.164
        t=.59*v
        bend=max(0,t-.35)
        q=-.14+min(t,.35)+.069*math.sin(min(bend*22,1.57))+.013*math.sin(u*20+v)
        h=.538-.84*bend+.007*math.cos(21*u+v*5)+.006*math.sin(12*v)
        return Vector((2.543-.986*q-.168*l,-1.135-.168*q+.986*l,F+h))
    m.sheet(cover,24,24,"M_LinenAged",flip=False)
    for u in (.047,.094,.877):
        m.pipe([cover(u,j/24)+Vector((-.002,0,.002)) for j in range(25)],.002,"M_PaintBlue",5)
    m.cylinder((-2.47,-4.822,F+3.02),(2.47,-4.822,F+3.02),.023,B,16)
    for side in (-1,1):
        height=1.15+side*.075
        def drape(u,v):
            knot=abs(v-height/3)
            fullness=min(1,2.0*knot)
            x=1.953+(u-.5)*(.236+.575*fullness)-.188*fullness
            y=-4.797+(.026+.058*fullness)*math.cos(u*29+v*.75)+.027*math.sin(v*9)
            z=.055+2.943*v+.034*math.sin(17*u+side)*(1-v)
            return Vector((side*x,y,F+z))
        m.sheet(drape,56,27,"M_Velvet",flip=side>0)
        for i in range(9):
            p=drape(i/8,1)
            m.pipe([p,Vector((p.x,-4.776,F+3.047)),Vector((p.x,-4.858,F+3.056)),
                    Vector((p.x,-4.863,F+2.972))],.006,B)
        for u in (.024,.974):
            m.pipe([drape(u,i/27)+Vector((0,.009,0)) for i in range(28)],.009,"M_Gilt")
        for j in (-1,1):
            m.pipe([Vector((side*(1.953+.177*math.cos(i*TAU/24)),-4.812+.111*math.sin(i*TAU/24),
                            F+height+.049+j*.012)) for i in range(25)],.012,"M_Gilt")
        m.pipe([(side*1.93,-4.697,F+height+.054),(side*1.89,-4.652,F+height-.056),
                (side*1.91,-4.645,F+height-.125)],.009,"M_Gilt")
        m.lathe([(.052,-.266),(.025,-.151),(.034,-.127),(.013,-.109)],
                (side*1.91,-4.645,F+height),"M_Gilt",16,cap_bottom=True)
    m.finish()


def pendant(room):
    m=K.Mesh("Games_Pendant")
    p=(0,Y,F)
    def turn(profile,mat,n=48):
        m.lathe(profile,p,mat,n)
    turn([(.027,3.261),(.113,3.28),(.129,3.304),(.186,3.311),(.297,3.37),
          (.367,3.379),(.382,3.399)],"M_Plaster")
    turn([(.021,2.366),(.016,2.397),(.013,3.211),(.061,3.25),(.066,3.276)],B,20)
    turn([(.064,2.313),(.096,2.362),(.054,2.397),(.026,2.458),(.009,2.47)],B)
    # Flared green glass with a milk glass underbelly and lobed brass galleries.
    dome=[(.405,2.044),(.407,2.11),(.367,2.134),(.281,2.236),(.163,2.312),(.081,2.329)]
    turn(dome,"M_LampGreen")
    turn([(.086,2.292),(.215,2.235),(.354,2.11),(.40,2.047)],"M_EnamelLit")
    turn([(.4,2.037),(.413,2.044),(.411,2.063),(.398,2.068)],B)
    turn([(.405,2.10),(.412,2.111),(.395,2.125),(.372,2.124)],B)
    turn([(.013,2.007),(.081,2.034),(.105,2.094),(.096,2.181),(.041,2.236)],"M_Bulb",24)
    turn([(.007,1.986),(.032,2.011),(.026,2.022)],B,20)
    for i in range(16):
        def polar(r,h,dt=0):
            a=TAU*i/16+dt
            return Vector((r*math.cos(a),Y+r*math.sin(a),F+h))
        m.pipe([polar(r+.002,z) for r,z in dome],.007,B,6)
        m.pipe([polar(.403,2.045-.045*math.sin(math.pi*j/8),TAU*j/128)
                for j in range(9)],.005,"M_Gilt",6)
        m.lathe([(.004,-.036),(.013,-.016),(.006,0)],polar(.403,2.001,TAU/32),B,8)
    m.finish()
    room.light("Pendant",(0,Y,F+1.966),"spot",energy=4.5,rng=4.8,shadow=True,angle=69,
               color=(1,.814,.564),size=.09,specular=.15,attenuation=1.0,fog=.3,cull=MASK)  # not on the puzzles: close under it their pages burn white
    room.light("Canopy",(0,Y,F+2.48),energy=1.6,rng=5.5,attenuation=.5,specular=.1,fog=.1,color=(1,.8,.56),cull=MASK | PUZZLE,fade=(11,3))
    # What the bright table and carpet throw back on to the chests at the sides.
    room.light("Carpet_bounce",(0,Y,F+.6),energy=1.3,rng=4.5,attenuation=.7,specular=0,fog=0,color=(1,.8,.56),cull=MASK | PUZZLE,fade=(11,3))
    for name,x,y,direction in (("Street",0,-4.82,(0,.93,-.37)),("West",-2.91,-2.75,(1,0,-.56)),
                               ("East",2.91,-2.75,(-1,0,-.56))):
        room.light(name,(x,y,F+2.23),"spot",energy=6.0 if x else 5.0,rng=4.5 if x else 4.2,specular=.3,angle=62,
                   color=(.61,.74,1),fwd=tuple(Vector(direction).normalized()),size=.22,cull=MASK,fade=(11,3))


def main():
    K.reset()
    K.MATS.clear()
    K.GLB_DIR = str(HERE.parents[2] / "game/art/rooms/games")
    room = Games("games","Games")
    triangle_leaf(room)
    shell(room)
    table(room)
    sideboards(room)
    cloth()
    pendant(room)
    for x,y,width in ((-.23,-1.37,1.58),(-2.049,-2.74,.87),(1.983,-2.57,.79)):
        room.decal("decal_scuff.png",(x,y,F),Z,(width,.79),depth=.12,alpha=.67,up=(0,1,0))
    for s in (-1,1):
        room.decal("decal_grime.png",(s*2.994,-1.51,F+1.17),(-s,0,0),(.82,1.22),alpha=.54)
    room.root = {"RoomLayer": MASK}
    room.probe("Probe_games", (-3.0,-5.0,F), (3.0,-.5,F+H))
    room.export()


if __name__ == "__main__":
    main()
