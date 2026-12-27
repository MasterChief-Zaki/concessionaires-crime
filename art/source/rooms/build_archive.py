"""Secretary's archive. Blender --background --factory-startup --python build_archive.py

Station coordinates are metres right, away from the player, up from the parquet.
Moving meshes are authored at reset. PuzzleSpot metadata gives local travel in
metres (Godot -Z is away), and the targets for the practice forms.
"""
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent / "exterior")]
import villa_kit as K
import villa_layout as L
import exterior_layout as E
from villa_kit import Mesh, Z
from library_fittings import drawer

AREA = L.room("secretary")
X0, Y0, X1, Y1 = AREA.rect
G, H = AREA.z, AREA.height
DOORS = {d.key: d for d in L.doors_of(AREA.key)}
LAYER = 1 << 14  # render layer 15: this room, lit by its own lamps alone (18 is the exterior's)
PUZZLE = 1 << 20  # render layer 21, the puzzles' props (PuzzleProp). Not layer 1: a person walking by would have the lamp redraw its shadow in every frame
WARM = (1.0, 0.86, 0.68)
OAK, DARK, BRASS = "M_Joinery", "M_JoineryDark", "M_Brass"
PAPER, RED, INK = "M_PaperTag", "M_Velvet", "M_Iron"
rng = random.Random(382)
ART = Path(K.GLB_DIR)


class Archive(K.Room):
    def write_scene(self):
        # Match the kit's editable prop overrides for the room's own GLB.
        super().write_scene()
        scene = Path(K.SCENE_DIR) / "archive.tscn"
        body = scene.read_text(encoding="utf8").replace("rooms/archive.glb", "rooms/archive/archive.glb")
        layers = []
        for ob in sorted(bpy.data.objects, key=lambda obj: obj.name):
            if ob.type == "MESH" and not ob.name.endswith("-colonly"):
                mask = 1 | LAYER | (K.SHELL_LAYER if ob.name == "Archive_Shell" else 0)
                layers.append(f'[node name="{ob.name}" parent="Model"]\nlayers = {mask}'
                              + ('\nsurface_material_override/0 = ExtResource("opal_lit")' if ob.name == "OpalDrop" else ""))
        body = body.replace('id="room"]\n', 'id="room"]\n\n[ext_resource type="Material" path="res://art/rooms/materials/M_OpalLit.tres" id="opal_lit"]\n', 1)
        body = body.replace('[node name="Lights"', "\n\n".join(layers) + '\n\n[node name="Lights"')
        scene.write_text(body + '\n[editable path="Model"]\n', encoding="utf8", newline="\n")


R = Archive("archive", "Archive")


def prop(key, pos, angle=0, scale=1):
    parts = {"desk_chair": ("desk_chair", "Hide"), "banker_lamp": ("banker_lamp", "Glow")}
    R.slot(key, pos, (-math.sin(angle), math.cos(angle), 0), lamp=True, scale=scale,
           over={n: {"layers": 1 | LAYER} for n in parts.get(key, (key,))})


def screened(m, glass, w, o):
    """Leave the exterior shutter and its glass alone. Opaque lining behind the inner sash."""
    m.face([w.at(s, z, -.259) for s, z in o.outline()], "M_WoodDull", facing=w.n)
    glass.face([w.at(s, z, -.218) for s, z in o.outline()], "M_GlassFrosted", facing=w.n)
    m.face([w.at(s, z, -.177) for s, z in o.arch()], "M_Mashrabiya", facing=w.n)
    for dx in (-.475, 0, .475):
        K.wall_box(m, w, o.s + dx - .022, o.s + dx + .022, o.zb + .01, o.zs, -.231, -.163, "M_Wood")
    for i in range(4):
        z = o.zb + .034 + i * (o.zs - o.zb - .034) / 3
        K.wall_box(m, w, o.s - .499, o.s + .499, z - .023, z + .023, -.202, -.152, "M_Wood")
    for j in range(-2, 3):
        t = j * math.pi / 6
        m.cylinder(w.at(o.s, o.zs, -.156),
                   w.at(o.s + .495 * math.sin(t), o.zs + .495 * math.cos(t), -.156), .013, "M_Wood", 6)
    K.wall_box(m, w, o.s - .56, o.s + .56, o.zb - .052, o.zb + .007, -.29, .095, "M_MarbleWhite")


def trim(m, w, ops):
    # Mitred returns keep the four runs of the office cornice from sharing end faces.
    for low, high, out, mat in [(H-.08, H, .22, "M_Plaster"), (H-.16, H-.08, .14, "M_Plaster"),
                               (H-.22, H-.16, .07, "M_Gilt"), (H-.44, H-.22, .03, "M_GiltFrieze"),
                               (H-.49, H-.44, .06, "M_Gilt")]:
        m.face([w.at(s, z, out) for s, z in ((out, low), (w.length-out, low), (w.length-out, high), (out, high))],
               mat, facing=w.n, uvs=[(0, 0), (w.length/.88, 0), (w.length/.88, 1), (0, 1)])
        m.face([w.at(0, low), w.at(w.length, low), w.at(w.length-out, low, out), w.at(out, low, out)], mat, facing=-Z)
    for o in ops:
        K.architrave(m, w, o, .11, .04, "M_Wood")
    for a, b in K.spans_without(w, .068, w.length-.068, ops, below=1.4):
        K.wainscot(m, w, a, b, 1.3)
    for a, b in K.spans_without(w, .031, w.length-.031, ops, pad=.12, below=3.0):
        K.wall_box(m, w, a, b, 3.0, 3.04, .001, .03, "M_Gilt")


def shell():
    assert AREA.rect == (-17.5, 10.3, -13.8, 16.0) and G == 5.4 and H == 4.2
    walls = K.room_walls(AREA.rect, G)
    d = DOORS["corridor_secretary"]
    assert d.at == (-15.6, 10.05) and DOORS["office_secretary"].at == (-13.65, 13.2)
    entrance = K.Opening(walls["s"].s_of(*d.at), d.width/2, 0, d.height, Y0-d.at[1])
    holes = dict(s=[entrance], w=[], n=[], e=[])  # continuous wall behind the registry
    sh, m = Mesh("Archive_Shell"), Mesh("Archive_Trim")
    glass = Mesh("Archive_IndoorGlass")  # dark: the room lamps leave it alone, and the shut shutters keep the rain off
    for item in E.OPENINGS:
        if item.room != AREA.key:
            continue
        face = item.face.lower()
        w = walls[face]
        assert item.shutters == "shut" and item.light == "dark" and item.width == 1
        o = K.Opening(w.s_of(*item.blender[:2]), item.width/2, item.sill-G, item.spring-G, item.depth, item.head)
        assert (w.at(o.s, (o.zb+o.apex())/2, -o.depth)-Vector(item.blender)).length < 1e-5
        holes[face].append(o)
        screened(m, glass, w, o)
    assert len(holes["w"]) == 2 and len(holes["n"]) == 1
    for k, w in walls.items():
        K.build_wall(sh, w, 0, H, holes[k], "M_Plaster", "M_Wood")
        trim(m, w, holes[k])
        gap = [(entrance.s-entrance.a, entrance.s+entrance.a, entrance.zs)] if k == "s" else []
        K.wall_collision(R, w, H, gap, .14 if k == "e" else .25)
    for z, mat, up in [(G, "M_Parquet", Z), (G+H, "M_Plaster", -Z)]:
        sh.face([(X0,Y0,z), (X1,Y0,z), (X1,Y1,z), (X0,Y1,z)], mat, facing=up)
    R.solid((X0, Y0, G-.25), (X1, Y1, G))
    # The kit's dado boxes have a hidden back face flush with the plaster.
    backs = [f for f in m.bm.faces if any(
        all(abs((v.co-w.at(0,0)).dot(w.n)) < 1e-5 for v in f.verts) for w in walls.values())]
    bmesh.ops.delete(m.bm, geom=backs, context="FACES")
    sh.finish()
    m.finish()
    glass.finish()


class Station:
    def __init__(self, key, x, y, degrees):
        self.key = "archive_" + key
        self.angle = math.radians(degrees)
        self.frame = Matrix.Translation((x, y, G)) @ Matrix.Rotation(self.angle, 4, "Z")
        self.start = set(bpy.data.objects)

    def at(self, *p):
        return self.frame @ Vector(p)

    def block(self, a, b):
        p, q = self.at(*a), self.at(*b)
        R.solid(tuple(map(min, p, q)), tuple(map(max, p, q)))

    def finish(self, focus, stand, **meta):
        for ob in set(bpy.data.objects) - self.start:
            ob.matrix_world = self.frame @ Matrix.Translation(ob.location)
        pt = self.at(*focus)
        foot = self.at(*stand, 0)
        direction = (foot-pt).xy.normalized().to_3d()
        R.marker("PuzzleSpots", "PuzzleSpot_"+self.key, pt, direction, stand_x=round(foot.x, 3),
                 stand_y=G, stand_z=round(-foot.y, 3), floor="upper", **meta)
        R.marker("Placeholders", "Placeholder_"+self.key, pt, direction, needs="blank practice stock")


def sheet(m, x, y, z, w, h):
    # Only the blank part of the outer ruled column. No headers, dates or sums.
    m.face([(x+dx*w, y+dy*h, z) for dx, dy in [(-.5,-.5), (.5,-.5), (.5,.5), (-.5,.5)]],
           "M_Ledger", facing=Z, uvs=[(.852,.254), (.945,.254), (.945,.80), (.852,.80)])


def check_board(s, top, west):
    """The two brass runners register in ten rows. A missing twin or matching totals."""
    m = Mesh("CarbonBed" if west else "BalanceBed")
    m.chamfer_box((-.405,.052,top-.002), (.405,.607,top+.012), "M_LeatherGreen", .006)
    z = top + .02
    for side in (-1, 1):
        x = side*.119
        name = ("Original" if side < 0 else "Duplicate") if west else ("Debit" if side < 0 else "Credit")
        shift = (-.044 if side < 0 else .044)
        p = Mesh("Slide_"+name, (x,.33+shift,z))
        p.box((x-.111,.135+shift,z-.007), (x+.111,.525+shift,z), INK if west else OAK)
        sheet(p, x, .33+shift, z+.0016, .215, .377)
        for i, count in enumerate([3, 5, 1, 4, 2, 6, 3, 2, 5]):
            y = .33+shift+(i-4)*.04
            if west and i == 5 and side > 0:
                continue
            # Equal amounts grouped in twos on debit and threes on credit.
            group = 2 if side < 0 else 3
            for j in range(count):
                split = 0 if west else .009*(j//group)
                u = x - side*(.084-.024*j-split)
                red = j == 0 if west else j//group % 2
                p.box((u-.007,y-.008,z+.002), (u+.007,y+.008,z+.0035), RED if red else INK)
        grip = x+side*.14
        p.chamfer_box((grip-.037,.301+shift,z-.005), (grip+.037,.359+shift,z+.009), BRASS)
        p.cylinder((grip,.33+shift,z+.006), (grip,.33+shift,z+.029), .018, DARK, 12)
        p.finish()
        for y in (.072, .588):
            m.box((x-.105,y-.012,z-.009), (x+.105,y+.012,z+.006), BRASS)
        u = side*.315
        m.box((u-.005,.088,z-.01), (u+.005,.572,z+.007), BRASS)
        for i in range(-4,5):
            y = .33+i*.044
            m.box((u-.022,y-.002,z-.006), (u+.022,y+.002,z+.003), RED if not i else PAPER)
    m.finish()
    s.finish((0,.33,z), (0,-.59), slides="Slide_Original Slide_Duplicate" if west else "Slide_Debit Slide_Credit",
             left_min_z=-.088, left_max_z=0, right_min_z=0, right_max_z=.088,
             left_target_z=-.044, right_target_z=.044, step_m=.044)


def docket(m, x, y, z, packs=1, scale=1):
    """Compressed quires, slipped covers, uneven fore edges and one faded binding tape."""
    for _ in range(packs):
        a = rng.uniform(-.135, .135)
        u, v = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        c = Vector((x+rng.uniform(-.013,.013), y+rng.uniform(-.016,.016), z))

        def pt(dx, dy, h):
            return c + (u*dx + v*dy + Z*h)*scale

        height = rng.uniform(.048,.086)
        cover = rng.choice(["M_PaperWrap", "M_LinenAged", "M_Leather", "M_PaperWrap"])
        for i in range(5):
            dx = rng.uniform(-.007,.007)
            dy = rng.uniform(-.009,.009)
            mat = cover if i in (0,4) else ["M_BookPages", "M_MapBlank", PAPER][i-1]
            low, high = [0,.004,height*.36,height*.8,height-.004,height][i:i+2]
            m.prism([pt(dx+p,dy+q,low) for p,q in ((-.133,-.168), (.133,-.168), (.133,.168), (-.133,.168))],
                    Z, (high-low)*scale, mat, back=i == 0)
        k = rng.uniform(-.055,.028)
        tape = rng.choice([RED, RED, "M_Linen", "M_LeatherGreen"])
        for y0,h0,y1,h1 in [(-.179,.002,-.179,height+.002),(-.179,height+.002,.179,height+.002),
                            (.179,height+.002,.179,.002)]:
            m.face([pt(k,y0,h0),pt(k+.022,y0,h0),pt(k+.022,y1,h1),pt(k,y1,h1)], tape,
                   facing=Z if h0 == h1 else -v if y0 < 0 else v)
        m.face([pt(dx,-.181,h) for dx,h in [(-.104,.013),(-.038,.013),(-.038,height-.008),(-.104,height-.008)]],
               PAPER, facing=-v)
        z += height*scale+.0006
    return z


def worn_top(m, half, depth, top):
    m.chamfer_box((-half,0,top-.06), (half,depth,top), OAK, .012)
    m.chamfer_box((.02-half,.016,top-.082), (half-.02,depth-.02,top-.055), DARK, .006)
    # Small irregular flashes of exposed end grain along the hand-worn edge.
    for i in range(round(half*26)):
        x = rng.uniform(.06-half,half-.06)
        t, d = rng.uniform(.006,.049), rng.uniform(.001,.004)
        y = -.0005-i*.000015
        m.face([(x,y,top-.016),(x+t*.4,y,top-.016-d),(x+t,y,top-.015)],
               "M_WoodScrubbed", facing=(0,-1,0))


def plan_drawer(name, front, a, b, low, high, depth):
    drawer(name, lambda u,z,o: Vector((u,front-o,z)), a,b,low,high,depth,pull="brass")
    # Keep the kit's fielded face, handle and pivot. Rebuild the four overlapping
    # boards of the tray as a rebated box, open above and against the front.
    ob = bpy.data.objects[name]
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    tray = [f for f in bm.faces if min(v.co.y for v in f.verts) > .02199]
    bmesh.ops.delete(bm,geom=tray,context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    m = Mesh(name+"_liner",ob.location)
    x0,x1,y0,y1,z0,z1 = a+.012,b-.012,front+.004,front+depth,low+.012,high-.03
    m.face([(x,y0,z) for x,z in ((a+.005,low+.005),(b-.005,low+.005),
                                 (b-.005,high-.005),(a+.005,high-.005))],OAK,facing=(0,1,0))
    m.box((x0,y0,z0),(x1,y1,z0+.009),OAK,skip=("-y",))
    for x in (x0,x1-.009):
        m.box((x,y0,z0+.009),(x+.009,y1,z1),OAK,skip=("-z","-y"))
    m.box((x0+.009,y1-.009,z0+.009),(x1-.009,y1,z1),OAK,skip=("-z","-x","+x"))
    liner = m.finish()
    ob.select_set(True)
    liner.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    ob.select_set(False)


def pedestal(m, center, half, height, count, prefix):
    for x in [center-half, center+half-.04]:
        m.chamfer_box((x,.042,.012), (x+.04,.65,height+.005), DARK)
    m.box((center-half+.02,.037,.006),(center+half-.02,.635,.099), OAK)
    m.box((center-half+.01,.61,.082),(center+half-.01,.663,height), DARK)
    step = (height-.099)/count
    for i in range(count):
        low = .099+step*i
        name = f"PlanDrawer_{prefix}_{i+1}"
        plan_drawer(name,.069,center-half+.045,center+half-.045,low+.004,low+step-.004,.49)
        if i == count-2:
            bpy.data.objects[name].location.y -= .062


def loose(m, x, y, base):
    # A carbon leaf projecting from below two practice copies.
    for i, mat in enumerate([PAPER, "M_SheetIron", PAPER, "M_MapBlank"]):
        a = rng.uniform(-.19,.19)
        outline = [(x+dx*math.cos(a)-dy*math.sin(a)+i*.011, y+dy*math.cos(a)+dx*math.sin(a)+i*.014,
                    base+.0004+.0017*i) for dx,dy in [(-.122,-.16),(.122,-.16),(.122,.16),(-.122,.16)]]
        m.prism(outline, Z, .0013, mat)


def task_lamp(s, x, y, z, label, twist):
    prop("banker_lamp", s.at(x,y,z), s.angle+twist)
    R.light(label, s.at(x,y-.084,z+.278), energy=.78, rng=2.35, color=WARM, specular=.14,
            size=.07, cull=LAYER | PUZZLE, fog=.15)


def west():
    s = Station("carbon", -16.66, 13, 90)
    m = Mesh("CopyCounter")
    worn_top(m,1.58,.74,.934)
    for i,x in enumerate([-1.087,1.087]):
        pedestal(m,x,.444,.854,5,"Copy"+str(i))
    m.box((-.647,.49,.04),(.648,.52,.858),DARK)
    m.box((-.66,.075,.126),(.66,.53,.167),OAK)
    for j in range(4):
        docket(m,-.456+.302*j,.287,.168,rng.randint(2,5),.88)
    # Shallow sorting bins on the pier between the shuttered windows.
    for k in range(4):
        x = -.455+k*.302
        m.box((x-.014,.57,1.24),(x+.014,.721,2.042), DARK)
    for k in range(4):
        z = 1.247+k*.26
        m.chamfer_box((-.481,.358,z-.025),(.481,.706,z),OAK)
        if k < 3:
            for j in range(3):
                if (k,j) != (1,2):
                    docket(m,(j-1)*.302,.523,z+.001,rng.randint(1,3),.84)
    m.chamfer_box((-.472,.704,1.231),(.472,.75,2.059),DARK)
    for x,y,n in [(-1.37,.44,4),(-1.023,.37,2),(.663,.424,3),(.994,.48,5)]:
        docket(m,x,y,.935,n)
    loose(m,-.676,.236,.934)
    loose(m,1.285,.213,.934)
    task_lamp(s,-.57,.564,.934,"Carbon_rake",.46)
    m.finish()
    s.block((-1.58,-.061,0), (1.58,.74,.934))
    check_board(s,.934,True)


def north():
    s = Station("balance",-15.65,15.12,0)
    m = Mesh("ReckoningDesk")
    worn_top(m,1.19,.75,.819)
    for i,x in enumerate([-.856,.856]):
        pedestal(m,x,.29,.74,3,"Desk"+str(i))
        s.block((x-.29,-.063,0),(x+.29,.69,.76))
    m.chamfer_box((-.58,.517,.23),(.58,.579,.744),DARK)
    m.cylinder((-.61,.404,.16),(.61,.404,.16),.019,BRASS)
    plan_drawer("PlanDrawer_Knee",.05,-.549,.549,.64,.735,.42)
    task_lamp(s,.63,.536,.819,"Ledger_rake",-.51)
    docket(m,-.98,.363,.82,4)
    prop("book_stack",s.at(-.656,.523,.819),-.17)
    loose(m,-.661,.177,.819)
    loose(m,.782,.18,.819)
    # The pot, ferrules and well-used pencils are all unmarked.
    m.lathe([(.041,0),(.05,.009),(.037,.12),(.041,.129),(.032,.131),(.029,.04),(0,.04)],
            (1.006,.464,.82), "M_Copper", 14)
    for i in range(6):
        a = i*math.tau/6
        p = Vector((1.006,.464,.867))
        v = Vector((.055*math.cos(a),.055*math.sin(a),rng.uniform(.149,.194)))
        m.cylinder(p,p+v*.97,.0055,RED if i%2 else OAK,6)
        m.cylinder(p+v*.964,p+v*1.04,.0036,"M_WoodScrubbed",6)
    m.finish()
    s.block((-1.19,0,0),(1.19,.75,.819))
    prop("desk_chair",s.at(-.754,-.46,.004), math.pi-.35)
    s.block((-1.09,-.79,0),(-.419,-.133,1))
    check_board(s,.819,False)


def ticket(m, x, y, z):
    m.box((x-.064,y-.008,z-.026), (x+.064,y+.002,z+.026), BRASS)
    m.face([(x+u,y-.0095,z+v) for u,v in [(-.055,-.018),(.055,-.018),(.055,.018),(-.055,.018)]],
           PAPER, facing=(0,-1,0))


def index_trays(m, x, z, rows):
    for j in range(rows):
        for i in range(4):
            u, h = x+(i-1.5)*.229, z+j*.182
            y = rng.uniform(.025,.047) if rng.random() > .08 else -.042
            m.box((u-.111,y,h),(u+.111,.395,h+.176), "M_SheetIron")
            ticket(m,u,y,h+.119)
            m.pipe([Vector((u+dx,y+dy,h+.047)) for dx,dy in [(-.048,.001),(-.048,-.024),
                    (-.037,-.035),(.037,-.035),(.048,-.024),(.048,.001)]], .005, BRASS, 5)


def selector(m):
    # Side notches distinguish the three sets of loose cards. The brass eyelets
    # remain open along the shaft, including at the fully inserted stop.
    for j, sides in enumerate([3,8,4]):
        x = (j-1)*.299
        for i in range(6):
            y = .087+.049*i
            z = 1.407+i*.028
            notch = (j-1)*.091
            outline = [(-.133,1.103),(.133,1.103),(.133,z),(.05,z),(.022,1.395),
                       (-.022,1.395),(-.05,z),(-.133,z)]
            if notch:
                start = 3 if notch > 0 else 7
                outline[start:start] = [(notch+.016,z),(notch,z-.034),(notch-.016,z)]
            m.prism([(x+a,y,b) for a,b in outline], (0,1,0), .006, PAPER if i%2 else "M_PaperWrap")
            # Each grommet sits in the notch mouth above the card.
            m.lathe([(.012,-.002),(.023,-.002),(.023,.008),(.012,.008),(.012,-.002)],
                    (x,y,1.415),BRASS,12,axis="y")
        # Match the guide symbol to the head of the rod.
        m.chamfer_box((x-.135,.007,1.081),(x+.135,.086,1.223), "M_SheetIron")
        for n, mat, r in [(0,BRASS,.058),(1,RED,.045)]:
            m.face([(x+r*math.sin(k*math.tau/sides),.005-n*.002,1.15+r*math.cos(k*math.tau/sides))
                    for k in range(sides)],mat,facing=(0,-1,0))
        # A fixed fork carries each rod even when it is pulled all the way out.
        m.chamfer_box((x-.054,-.065,1.197),(x+.054,.023,1.215),BRASS)
        m.cylinder((x,-.038,1.209),(x,-.038,1.399),.011,INK)
        m.lathe([(.01,-.014),(.024,-.014),(.024,.014),(.01,.014),(.01,-.014)],
                (x,-.038,1.415),BRASS,12,axis="y")
        pin = Mesh(f"ClauseRod_{j+1}",(x,-.189,1.415))
        pin.cylinder((x,-.205,1.415),(x,.135,1.415),.008,BRASS,10)
        pin.lathe([(.009,-.216),(.027,-.213),(.03,-.186),(.018,-.172),(.009,-.17)],
                  (x,0,1.415),OAK,12,axis="y")
        pin.cylinder((x,-.22,1.415),(x,-.207,1.415),.021,BRASS,sides)
        pin.finish()


def rack():
    s = Station("clauses",-14.38,13.883,-90)
    m = Mesh("Registry")
    m.box((-1.552,.409,.017),(1.552,.482,2.904),DARK)
    for x in [-1.545,-.515,.515,1.545]:
        m.chamfer_box((x-.047,-.012,.01),(x+.047,.422,2.892),DARK,.009)
        m.chamfer_box((x-.027,-.028,.261),(x+.027,-.006,2.776),OAK,.008)
        for z in [.244,2.756]:
            m.box((x-.048,-.036,z),(x+.048,.037,z+.022),BRASS)
    for z,t,d in [(.201,.193,.048),(.984,.045,.042),(1.079,.087,.101),(1.778,.053,.036),
                  (2.162,.041,.039),(2.539,.039,.035),(2.895,.053,.057),(2.94,.051,.089)]:
        m.chamfer_box((-1.598,-d,z-t),(1.598,.448,z),OAK if t < .06 else DARK,.008)
    for i in [-1,0,1]:
        x = i*1.03
        index_trays(m,x,.207,4)
        if i:
            index_trays(m,x,1.093,3)
            m.box((x-.46,.003,1.647),(x+.46,.407,1.682),OAK)
        for j,h in enumerate([1.778,2.162,2.539]):
            if (i,j) in [(-1,0),(1,1),(0,2)]:
                prop("book_row_a",s.at(x,.067,h+.001),s.angle, .94)
            elif (j+i)%2:
                for k in range(3):
                    xx = x+(k-1)*.305
                    y = rng.uniform(.009,.059)
                    top = h + rng.uniform(.226,.284)
                    m.chamfer_box((xx-.14,y,h+.001),(xx+.14,.379,top),
                                  rng.choice(["M_PaperWrap","M_LinenAged","M_LeatherGreen"]), .006)
                    m.box((xx-.147,y-.007,top-.042),(xx+.147,.387,top+.005), DARK)
                    ticket(m,xx,y,h+.125)
            else:
                for k in range(3):
                    docket(m,x+(k-1)*.304,.203,h+.001,rng.randint(2,4),.9)
    selector(m)
    for k in [-4,-3,1,2,3]:
        docket(m,k*.32,.187,2.941,rng.randint(1,4),.91)
    m.finish()
    s.block((-1.6,-.109,0),(1.6,.49,2.94))
    s.finish((0,.02,1.39),(0,-.75), rods="ClauseRod_1 ClauseRod_2 ClauseRod_3",
             min_z=-.224,max_z=0, target_z=-.224)


def stamp(m, side):
    # Each semicircle has half an eight-pointed star in relief. The tiny
    # centre seam stays open so either die can travel independently.
    for r, height, mat in [(.089,.005,BRASS),(.078,.007,"M_PaperWrap"),(.066,.011,BRASS)]:
        star = r == .066
        points = []
        for i in range(17):
            t = math.pi*i/16
            radius = r*.61 if star and i%4 == 2 else r
            points.append((side*(.001+radius*math.sin(t)), radius*math.cos(t), height))
        m.face(points,mat,facing=Z)
        for a,b in zip(points,points[1:]):
            m.face([a,b,(*b[:2],.001),(*a[:2],.001)],mat,facing=(a[0],a[1],0))


def press():
    s = Station("seal",-14.61,11.34,-90)
    m = Mesh("ReturnPress")
    t = .887
    worn_top(m,.68,.714,t)
    pedestal(m,.347,.274,t-.081,4,"Seal")
    for y in [.099,.574]:
        m.lathe([(.033,0),(.053,.06),(.039,.105),(.025,.48),(.046,.53),(.052,.576),
                 (.032,.633),(.055,.688),(.055,t-.075)],(-.542,y,0),DARK,10)
    m.chamfer_box((-.59,.06,.148),(.077,.638,.195),OAK)
    docket(m,-.38,.34,.196,3)
    docket(m,.468,.384,t+.001,3)
    loose(m,-.479,.264,t)
    m.chamfer_box((-.304,.018,t-.003),(.304,.679,t+.048), "M_IronWorn", .012)
    for x in [-.247,.247]:
        m.lathe([(.061,0),(.062,.049),(.045,.061),(.026,.092),(.026,.343),(.047,.364),(.046,.408),
                 (.028,.437),(0,.437)],(x,.467,t+.043),INK,14)
        m.cylinder((x,.467,t+.134),(x,.467,t+.149),.031,BRASS,12)
        m.box((x-.009,.03,t+.046),(x+.009,.662,t+.063),BRASS)
    m.chamfer_box((-.292,.398,t+.398),(.292,.537,t+.456),INK,.014)
    m.cylinder((0,.467,t+.375),(0,.467,t+.474),.062,BRASS,16)
    # Book press screw profile, with a longer stroke above a dry seal platen.
    screw = Mesh("SealScrew",(0,.467,t+.454))
    profile = [(0,.17)]
    for i in range(16):
        z = .17+i*.0225
        profile += [(.021,z),(.014,z+.011)]
    profile += [(.018,.545),(.034,.555),(.034,.6),(.016,.612),(0,.615)]
    screw.lathe(profile,(0,.467,t),INK,10)
    screw.cylinder((-.21,.422,t+.578),(.21,.512,t+.578),.01,INK)
    for side in (-1,1):
        screw.lathe([(0,-.022),(.017,-.015),(.022,0),(.017,.015),(0,.022)],
                    (.21*side,.467+.045*side,t+.578),BRASS,10)
    screw.finish()
    plate = Mesh("SealPlaten",(0,.467,t+.17))
    plate.chamfer_box((-.161,.328,t+.14),(.161,.606,t+.183),INK)
    plate.cylinder((0,.467,t+.117),(0,.467,t+.154),.107,BRASS,24)
    plate.finish()
    bed = Mesh("SealCarriage",(0,.189,t+.056))
    bed.chamfer_box((-.226,.033,t+.049),(.226,.345,t+.062),OAK)
    bed.box((-.19,.042,t+.061),(.19,.34,t+.065),PAPER)
    for x in (-.16,.16):
        bed.cylinder((x,.018,t+.056),(x,.045,t+.056),.012,BRASS)
    bed.finish()
    for sign, name in [(-1,"Left"),(1,"Right")]:
        y = .189+sign*.034
        die = Mesh("SealHalf_"+name,(0,0,0))
        stamp(die,sign)
        die.chamfer_box((.073*sign,-.012,.002),(.136*sign,.012,.009),BRASS)
        die.cylinder((.134*sign,0,.004),(.134*sign,0,.022),.013,RED)
        die.origin = Vector((0,y,t+.065))
        die.finish()
    m.finish()
    s.block((-.68,-.063,0),(.68,.72,t))
    s.finish((0,.189,t+.08),(0,-.62), halves="SealHalf_Left SealHalf_Right",
             left_min_z=-.068,left_max_z=0,right_min_z=0,right_max_z=.068,
             left_target_z=-.034,right_target_z=.034,step_m=.034,
             carriage_z=-.278, stroke_y=-.041, screw_degrees=656)


def light():
    m = Mesh("OpalDrop")
    x,y,z = -15.64,12.94,G+2.69
    m.lathe([(.023,-.159),(.082,-.142),(.143,-.087),(.169,-.03),(.167,.031),
             (.14,.093),(.095,.123),(.061,.154)], (x,y,z),"M_Bulb",20)
    m.lathe([(.011,0),(.012,.15),(.052,.144),(.041,.196),(.017,.212),(.008,.255),
             (.007,H-2.78),(.043,H-2.76),(.083,H-2.735),(.108,H-2.686)],(x,y,z),BRASS,16)
    m.lathe([(0,-.22),(.018,-.202),(.015,-.173),(.051,-.16),(.054,-.142)],(x,y,z),BRASS,12)
    m.cylinder((x,y,z-.016),(x,y,z+.001),.172,BRASS,20)
    m.finish()
    R.light("Opal", (x,y,z-.198), color=WARM, energy=1.8, rng=6.0, size=.14, shadow=True,
            attenuation=.72, specular=.3, cull=LAYER | PUZZLE)
    R.light("Parquet_bounce",(x,y,G+.49), color=WARM, energy=.55, rng=4.1,
            attenuation=.65, specular=.04, fog=0, cull=LAYER)
    R.light("Upper_bounce",(x,y,G+3.28), color=WARM, energy=.5, rng=4.2,
            attenuation=.67, specular=0, fog=0, cull=LAYER)
    # Off the pale wall by the door, on the end of the big shelf.
    R.light("Door_bounce",(-15.0,10.45,G+1.8), color=WARM, energy=1.5, rng=3.0,
            attenuation=.67, specular=0, fog=0, cull=LAYER)


def main():
    K.reset()
    K.MATS.clear()
    K.GLB_DIR = str(ART / "archive")
    shell()
    west()
    north()
    rack()
    press()
    light()
    bpy.context.view_layer.update()
    R.root = {"RoomLayer": LAYER}
    R.probe("Probe_archive", (X0, Y0, G), (X1, Y1, G + H))
    R.export()


if __name__ == "__main__":
    main()
