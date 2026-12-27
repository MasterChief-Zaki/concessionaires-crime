"""Nadia's animations. Clips are authored procedurally on temporary IK controls (feet, hands on
the tray), then baked to plain FK keys on the humanoid skeleton and the controls are removed.
All clips are in place; the turns carry their rotation on the Root bone (root motion).
Exec'd by build_nadia.py (needs nadia_lib in globals)."""

from mathutils import Euler, Quaternion

FPS = 30
TRAY_REST = Vector((0.05, -0.33, 1.13))   # full body: lower chest height, a forearm out in front
# First person: the tray rides out in front, a little to her left and about 25 degrees below
# the eye (eye centre is at about (0, -0.12, 1.51)), so its far rim, her steadying right hand on
# the near rim and her bandaged left forearm under it all sit in the lower half of the view.
FP_TRAY = Vector((0.045, -0.50, 1.325))
FP_TILT = -7.0  # far edge raised a touch, so more of the tray faces the eye
FOOT_X = 0.095


# ------------------------------------------------------------------ rig additions
def add_tray_anchor(rig):
    """TrayAnchor: an extra, non-humanoid bone that carries the tray. In its rest pose its axes
    match Godot's (Y up), so a tray scene attached with BoneAttachment3D needs no offset."""
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    eb = rig.data.edit_bones.get("TrayAnchor") or rig.data.edit_bones.new("TrayAnchor")
    eb.head = TRAY_REST
    eb.tail = TRAY_REST + Vector((0, 0, 0.1))
    eb.roll = 0.0
    eb.parent = rig.data.edit_bones["Root"]
    eb.use_deform = False
    bpy.ops.object.mode_set(mode="OBJECT")


# ------------------------------------------------------------------ helpers
def rest_q(rig, name):
    return rig.data.bones[name].matrix_local.to_quaternion()


def rot_world(rig, name, q_world):
    """Pose rotation that applies q (given in armature-space axes) to a bone at rest."""
    r = rest_q(rig, name)
    return r.inverted() @ q_world @ r


def eul(x=0.0, y=0.0, z=0.0):
    return Euler((math.radians(x), math.radians(y), math.radians(z))).to_quaternion()


def key_rot(rig, name, q_world, frame):
    pb = rig.pose.bones[name]
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = rot_world(rig, name, q_world)
    pb.keyframe_insert("rotation_quaternion", frame=frame, group=name)


def key_loc(rig, name, d_world, frame):
    pb = rig.pose.bones[name]
    pb.location = rest_q(rig, name).inverted() @ Vector(d_world)
    pb.keyframe_insert("location", frame=frame, group=name)


def key_obj(obj, mat, frame):
    obj.matrix_world = mat
    obj.keyframe_insert("location", frame=frame)
    obj.keyframe_insert("rotation_quaternion", frame=frame)


def empty(name, size=0.05, parent=None):
    e = bpy.data.objects.get(name)
    if e is None:
        e = bpy.data.objects.new(name, None)
        collection("Controls").objects.link(e)
    e.empty_display_size = size
    e.empty_display_type = "ARROWS"
    e.rotation_mode = "QUATERNION"
    e.parent = parent
    return e


def hand_frames(rig, side):
    """Rest-pose finger direction, knuckle line (towards the thumb) and palm normal."""
    b = rig.data.bones
    h = b[f"{side}Hand"]
    f = (b[f"{side}MiddleProximal"].head_local - h.head_local).normalized()
    across = (b[f"{side}IndexProximal"].head_local - b[f"{side}LittleProximal"].head_local)
    across = (across - f * across.dot(f)).normalized()
    n = f.cross(across) * (1 if side == "Left" else -1)
    return f, across, n


def frame_quat(f, n):
    """Rotation whose columns are (f x n, f, n)-ish, as a quaternion."""
    x = f.cross(n).normalized()
    n2 = x.cross(f).normalized()
    return Matrix((x, f, n2)).transposed().to_quaternion()


def hand_target_rot(rig, side, fingers_world, palm_world):
    """World rotation for the hand bone so its fingers and palm point as asked."""
    f0, a0, n0 = hand_frames(rig, side)
    q_rest = frame_quat(f0, n0)
    q_goal = frame_quat(fingers_world.normalized(), palm_world.normalized())
    delta = q_goal @ q_rest.inverted()
    return delta @ rest_q(rig, f"{side}Hand")


FINGERS = ("Thumb", "Index", "Middle", "Ring", "Little")
SEGS = {"Thumb": ("Metacarpal", "Proximal", "Distal"), "default": ("Proximal", "Intermediate", "Distal")}


def key_fingers(rig, side, curls, frame, spread=0.0):
    """curls: {finger: (deg, deg, deg)} bending towards the palm."""
    f0, a0, n0 = hand_frames(rig, side)
    for fing, angles in curls.items():
        segs = SEGS["Thumb"] if fing == "Thumb" else SEGS["default"]
        for seg, ang in zip(segs, angles):
            name = f"{side}{fing}{seg}"
            b = rig.data.bones[name]
            fd = (b.tail_local - b.head_local).normalized()
            axis = fd.cross(n0).normalized() if fing != "Thumb" else a0.cross(n0).normalized() * 0 + fd.cross(n0 + a0 * 0.6).normalized()
            q = Quaternion(axis, math.radians(ang))
            if seg in ("Proximal", "Metacarpal") and fing != "Thumb" and spread:
                idx = {"Index": -1.0, "Middle": -0.3, "Ring": 0.4, "Little": 1.0}[fing]
                q = Quaternion(n0, math.radians(spread * idx) * (1 if side == "Left" else -1)) @ q
            key_rot(rig, name, q, frame)


# Both holds are solved against the tray's shape: no point of a hand lies inside it, and the pads touch it within 2 mm.
# The thumb's fourth number turns it in the palm's plane (kit_hands.py).
# The flat of the hand under the tray, the finger pads against it.
HOLD_UNDER = {"Thumb": (-19.9, -9.9, 12.9, -8.7), "Index": (-2.5, 15.0, 8.2), "Middle": (1.2, 14.9, 8.2), "Ring": (7.3, 14.6, 8.0), "Little": (15.2, 13.5, 7.4)}
UNDER_SPREAD, UNDER_DEPTH, UNDER_PITCH, UNDER_ROLL = 13.6, -0.0277, -0.134, -0.121
# The right hand at the edge: the fingers under the tray, the rim before the ball of the thumb, the thumb on top of it.
HOLD_RIM = {"Thumb": (17.0, -15.0, -18.9, 22.0), "Index": (-10.5, 2.4, 1.3), "Middle": (1.0, 9.8, 5.4), "Ring": (8.7, 14.9, 8.2), "Little": (17.3, 17.9, 9.8)}
RIM_SPREAD, RIM_PLACE, RIM_FINGERS, RIM_PALM = 4.2, (-0.2135, 0.1109, -0.0045), (0.586, -0.777, -0.230), (0.452, 0.079, 0.888)


# ------------------------------------------------------------------ controls
class Controls:
    def __init__(self, rig):
        self.rig = rig
        pose_clear(rig)
        self.tray = empty("C_Tray", 0.15)
        self.hand = {}
        self.foot = {}
        self.pole_leg = {}
        self.pole_arm = {}
        for side in ("Left", "Right"):
            self.hand[side] = empty(f"C_Hand{side}", 0.06, self.tray)
            self.pole_arm[side] = empty(f"C_Elbow{side}", 0.04, self.tray)
            self.foot[side] = empty(f"C_Foot{side}", 0.08)
            self.pole_leg[side] = empty(f"C_Knee{side}", 0.04)
        rig.animation_data_create()
        for pb in rig.pose.bones:
            pb.rotation_mode = "QUATERNION"
            for c in list(pb.constraints):
                pb.constraints.remove(c)
        self.rest_feet()
        for side in ("Left", "Right"):
            self._ik(f"{side}LowerLeg", self.foot[side], self.pole_leg[side])
            c = rig.pose.bones[f"{side}Foot"].constraints.new("COPY_ROTATION")
            c.target = self.foot[side]
            self._ik(f"{side}LowerArm", self.hand[side], self.pole_arm[side])
            c = rig.pose.bones[f"{side}Hand"].constraints.new("COPY_ROTATION")
            c.target = self.hand[side]
        # The anchor bone follows the tray but keeps its rest axes relative to it (Y up in Godot).
        anchor = empty("C_TrayBone", 0.05, self.tray)
        anchor.rotation_mode = "QUATERNION"
        anchor.rotation_quaternion = rig.data.bones["TrayAnchor"].matrix_local.to_quaternion()
        c = rig.pose.bones["TrayAnchor"].constraints.new("COPY_TRANSFORMS")
        c.target = anchor
        self.calibrate_poles()

    def _ik(self, bone, target, pole):
        c = self.rig.pose.bones[bone].constraints.new("IK")
        c.target = target
        c.pole_target = pole
        c.chain_count = 2
        c.use_tail = True
        c.name = "IK"

    def rest_feet(self):
        rig = self.rig
        for side, s in (("Left", 1), ("Right", -1)):
            b = rig.data.bones[f"{side}Foot"]
            m = rig.matrix_world @ b.matrix_local
            self.foot[side].matrix_world = m
            knee = rig.data.bones[f"{side}LowerLeg"].head_local
            self.pole_leg[side].matrix_world = Matrix.Translation(knee + Vector((0, -0.6, 0)))

    def calibrate_poles(self):
        """Pick each IK pole angle so the chain reproduces the rest pose."""
        rig = self.rig
        dg = bpy.context.evaluated_depsgraph_get()
        # Arms: put the hand targets at the rest hands for calibration.
        self.tray.matrix_world = Matrix.Identity(4)
        for side, s in (("Left", 1), ("Right", -1)):
            hb = rig.data.bones[f"{side}Hand"]
            self.hand[side].matrix_world = Matrix.Translation(hb.head_local) @ hb.matrix_local.to_quaternion().to_matrix().to_4x4()
            elbow = rig.data.bones[f"{side}LowerArm"].head_local
            self.pole_arm[side].matrix_world = Matrix.Translation(elbow + Vector((s * 0.25, 0.4, -0.1)))
        for bone, ref in (("LeftLowerLeg", "LeftLowerLeg"), ("RightLowerLeg", "RightLowerLeg"),
                          ("LeftLowerArm", "LeftLowerArm"), ("RightLowerArm", "RightLowerArm")):
            c = rig.pose.bones[bone].constraints["IK"]
            best, err = 0, 1e9
            for deg in range(-180, 180, 5):
                c.pole_angle = math.radians(deg)
                dg.update()
                pb = rig.pose.bones[ref]
                parent = pb.parent
                e = (pb.head - rig.data.bones[ref].head_local).length + \
                    (parent.matrix.to_quaternion().rotation_difference(rig.data.bones[parent.name].matrix_local.to_quaternion())).angle * 0.05
                if e < err:
                    best, err = deg, e
            c.pole_angle = math.radians(best)

    # -------------------------------------------------------------- per-frame setters
    def set_tray(self, pos, tilt=(0.0, 0.0, 0.0), yaw=0.0, frame=0):
        self.yaw = yaw
        q = eul(z=yaw) @ eul(*tilt)
        key_obj(self.tray, Matrix.Translation(pos) @ q.to_matrix().to_4x4(), frame)

    def flat_under(self, side, x, y, heading):
        """Place and rotation, in the tray's space, of a hand that lies flat under it with its fingers along `heading`."""
        h = Vector((*heading, 0.0)).normalized()
        thumb = Vector((0, 0, 1)).cross(h) * (1 if side == "Left" else -1)
        q = hand_target_rot(self.rig, side, h + Vector((0, 0, UNDER_PITCH)), Vector((0, 0, 1)) + thumb * UNDER_ROLL)
        return Vector((x, y, UNDER_DEPTH)), q

    def set_hands(self, frame, fp=False):
        """Full body: both palms flat under the tray. First person: the left under it, the right at its near-right edge."""
        rig = self.rig
        tq = self.tray.matrix_world.to_quaternion()
        tp = self.tray.matrix_world.to_translation()
        if fp:
            place = {"Left": self.flat_under("Left", 0.080, 0.075, (-0.36, -0.93)),
                     "Right": (Vector(RIM_PLACE), hand_target_rot(rig, "Right", Vector(RIM_FINGERS), Vector(RIM_PALM)))}
        else:
            place = {"Left": self.flat_under("Left", 0.055, 0.055, (-0.25, -0.97)),
                     "Right": self.flat_under("Right", -0.120, 0.060, (0.20, -0.98))}
        for side, s in (("Left", 1), ("Right", -1)):
            off, q = place[side]
            key_obj(self.hand[side], Matrix.Translation(tp + tq @ off) @ (tq @ q).to_matrix().to_4x4(), frame)
            pole = Vector((s * 0.55, 0.55, -0.35)) if not fp else Vector((s * 0.7, 0.35, -0.45))
            key_obj(self.pole_arm[side], Matrix.Translation(tp + eul(z=self.yaw) @ pole), frame)
        key_fingers(rig, "Left", HOLD_UNDER, frame, spread=UNDER_SPREAD)
        key_fingers(rig, "Right", HOLD_RIM if fp else HOLD_UNDER, frame, spread=RIM_SPREAD if fp else UNDER_SPREAD)

    def set_foot(self, side, ankle, yaw=0.0, pitch=0.0, frame=0, toe=0.0):
        rig = self.rig
        b = rig.data.bones[f"{side}Foot"]
        q = eul(z=yaw) @ eul(x=pitch) @ b.matrix_local.to_quaternion()
        key_obj(self.foot[side], Matrix.Translation(ankle) @ q.to_matrix().to_4x4(), frame)
        fwd = eul(z=yaw) @ Vector((0, -1, 0))
        key_obj(self.pole_leg[side], Matrix.Translation(ankle + fwd * 0.6 + Vector((0, 0, 0.42))), frame)
        key_rot(rig, f"{side}Toes", Quaternion(eul(z=yaw) @ Vector((1, 0, 0)), math.radians(toe)), frame)

    def remove(self):
        rig = self.rig
        for pb in rig.pose.bones:
            for c in list(pb.constraints):
                pb.constraints.remove(c)
        for name in [o.name for o in bpy.data.objects if o.name.startswith("C_")]:
            bpy.data.objects.remove(bpy.data.objects[name])


def pose_clear(rig):
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.location = (0, 0, 0)
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.scale = (1, 1, 1)


def ground_foot(heel_up, toe_pivot_ankle, rest_ankle_z=0.067, foot_len=0.125):
    """Ankle offset (forward, up) when the heel lifts by `heel_up` degrees about the ball."""
    a = math.radians(heel_up)
    return -foot_len * (1 - math.cos(a)) * 0, foot_len * math.sin(a)


# ------------------------------------------------------------------ body motion helpers
def key_body(ctl, frame, hips=(0, 0, 0), hip_rot=(0, 0, 0), spine=(0, 0, 0), chest=(0, 0, 0),
             neck=(0, 0, 0), head=(0, 0, 0), root_yaw=0.0):
    rig = ctl.rig
    key_rot(rig, "Root", eul(z=root_yaw), frame)
    key_loc(rig, "Hips", hips, frame)
    key_rot(rig, "Hips", eul(*hip_rot), frame)
    key_rot(rig, "Spine", eul(*spine), frame)
    key_rot(rig, "Chest", eul(*chest), frame)
    key_rot(rig, "UpperChest", eul(*[c * 0.6 for c in chest]), frame)
    key_rot(rig, "Neck", eul(*neck), frame)
    key_rot(rig, "Head", eul(*head), frame)
    for side in ("Left", "Right"):
        key_rot(rig, f"{side}Shoulder", eul(), frame)


# The side panels and their own leg: how much of the thigh's forward swing the panel tips with (and its cap), how far
# it stands off a raised knee per degree of swing, and how it gives way to a leg stepping out (past the spread the
# skirt's flare already clears, up to a cap that keeps the hem below the leg skin's cut edge).
SIDE_FOLLOW, SIDE_CAP, SIDE_OFF = 0.7, 40.0, 0.12
SPREAD_FREE, SPREAD_CAP = 8.0, 6.0


def key_skirt(ctl, frame, swing_l, swing_r, sway=0.0, lift=0.0, cap=24.0, spread_l=0.0, spread_r=0.0):
    """Skirt panels follow the thighs (swing in degrees, + forward; spread, + outward) with a little lag. The front
    follows enough of the swing that the knee stays under the skirt and the apron in a stride, a step of a turn or
    on a stair, capped (higher on a stair) so the hem does not lift off the shins. Each side panel follows its own
    leg: a raised knee sits between the front panel and the side one, so the side tips forward with its thigh and
    stands off it, and gives way to a leg stepping out, or the knee comes through the skirt's side."""
    rig = ctl.rig
    fwd = max(swing_l, swing_r, 0.0)
    back = min(swing_l, swing_r, 0.0)
    front = min(fwd * 0.6, cap)
    key_rot(rig, "SkirtFront1", eul(x=-(front + lift)), frame)
    key_rot(rig, "SkirtFront2", eul(x=-front * 0.4), frame)
    key_rot(rig, "SkirtBack1", eul(x=-(back * 0.5) + lift * 0.3), frame)
    key_rot(rig, "SkirtBack2", eul(x=-back * 0.2), frame)
    tip_l = min(max(swing_l, 0.0) * SIDE_FOLLOW, SIDE_CAP)
    tip_r = min(max(swing_r, 0.0) * SIDE_FOLLOW, SIDE_CAP)
    off_l = max(max(swing_l, 0.0) * SIDE_OFF, min(max(spread_l - SPREAD_FREE, 0.0), SPREAD_CAP))
    off_r = max(max(swing_r, 0.0) * SIDE_OFF, min(max(spread_r - SPREAD_FREE, 0.0), SPREAD_CAP))
    # About Y, + swings the left panel in and the right one out. The sway leans both; a leg only ever pushes its
    # own panel out, and takes over from the sway as it starts to push.
    lean_l = sway + (min(sway, -off_l) - sway) * smoothstep(0.0, 2.0, off_l)
    lean_r = sway + (max(sway, off_r) - sway) * smoothstep(0.0, 2.0, off_r)
    key_rot(rig, "SkirtLeft1", eul(x=-tip_l, y=lean_l), frame)
    key_rot(rig, "SkirtLeft2", eul(y=sway * 0.5), frame)
    key_rot(rig, "SkirtRight1", eul(x=-tip_r, y=lean_r), frame)
    key_rot(rig, "SkirtRight2", eul(y=sway * 0.5), frame)


def thigh_swing(rig, frame):
    """The thighs' real swing at a frame, once the feet and body are keyed: what the skirt has to clear, a raised
    knee on a stair included. Returns (left, right) forward swing and (left, right) outward spread, in degrees,
    measured in her own frame (the skirt bones turn with Root, so a turn must not read as a swing)."""
    bpy.context.scene.frame_set(frame)
    turn = rig.pose.bones["Root"].matrix.to_quaternion() @ rest_q(rig, "Root").inverted()
    swing, spread = [], []
    for side, s in (("Left", 1.0), ("Right", -1.0)):
        pb = rig.pose.bones[f"{side}UpperLeg"]
        d = turn.inverted() @ (pb.tail - pb.head)
        swing.append(math.degrees(math.atan2(-d.y, -d.z)))
        spread.append(math.degrees(math.atan2(s * d.x, -d.z)))
    return swing, spread


def skirt_clearance(rig, legs, skirt, apron, clips):
    """Checks every frame of the clips for leg skin standing outside the skirt: a leg vertex counts when no cloth
    covers it looking outward from the hips' axis while the skirt lies between it and the axis. Returns
    {clip: (leg-frames at fault, worst depth in metres)}; all zeros is the aim."""
    from mathutils.bvhtree import BVHTree
    scene = bpy.context.scene
    names = {g.index: g.name for g in legs.vertex_groups}
    leg_verts = [v.index for v in legs.data.vertices
                 if sum(g.weight for g in v.groups if names[g.group].endswith(("UpperLeg", "LowerLeg"))) > 0.5]
    side = {i: 0 if legs.data.vertices[i].co.x > 0 else 1 for i in leg_verts}

    def cloth_bvh(objs, dg):
        bm = bmesh.new()
        for o in objs:
            ev = o.evaluated_get(dg)
            me = ev.to_mesh()
            me.transform(o.matrix_world)
            bm.from_mesh(me)
            ev.to_mesh_clear()
        bvh = BVHTree.FromBMesh(bm)
        bm.free()
        return bvh

    ad = rig.animation_data
    before = ad.action
    muted = [(t, t.mute) for t in ad.nla_tracks]
    for t, _ in muted:
        t.mute = True
    out = {}
    for clip in clips:
        act = bpy.data.actions[clip]
        ad.action = act
        if hasattr(ad, "action_slot") and getattr(act, "slots", None):
            ad.action_slot = act.slots[0]
        faults, worst = 0, 0.0
        for f in range(int(act.frame_range[1]) + 1):
            scene.frame_set(f)
            dg = bpy.context.evaluated_depsgraph_get()
            inner, cover = cloth_bvh([skirt], dg), cloth_bvh([skirt, apron], dg)
            ev = legs.evaluated_get(dg)
            me = ev.to_mesh()
            hips = rig.matrix_world @ rig.pose.bones["Hips"].head
            bad = [False, False]
            for i in leg_verts:
                p = legs.matrix_world @ me.vertices[i].co
                d = Vector((p.x - hips.x, p.y - hips.y, 0.0))
                reach = d.length
                if reach < 1e-4:
                    continue
                d.normalize()
                if cover.ray_cast(p + d * 1e-4, d, 1.5)[0] is not None:
                    continue
                hit = inner.ray_cast(p - d * 1e-4, -d, reach)
                if hit[0] is not None:
                    bad[side[i]] = True
                    worst = max(worst, hit[3])
            ev.to_mesh_clear()
            faults += sum(bad)
        out[clip] = (faults, worst)
    ad.action = before
    for t, m in muted:
        t.mute = m
    return out


def rest_ankle(rig, side):
    return rig.data.bones[f"{side}Foot"].head_local.copy()


# ------------------------------------------------------------------ clips
def clip_idle(ctl, n=120, fp=False):
    rig = ctl.rig
    tray0 = FP_TRAY if fp else TRAY_REST
    for f in range(n + 1):
        t = f / n
        w = 2 * math.pi * t
        breath = math.sin(w * 3)          # three breaths in four seconds
        shift = math.sin(w)               # one slow weight shift
        key_body(ctl, f, hips=(0.012 * shift, 0, -0.004 + 0.002 * math.cos(w * 2)),
                 hip_rot=(0, 1.5 * shift, 0.8 * shift), spine=(0.6 * breath, -0.8 * shift, 0),
                 chest=(0.8 * breath, -0.5 * shift, 0), neck=(0, 0.4 * shift, 0),
                 head=(-1.0 * breath * 0.3, 0.6 * shift, 2.0 * math.sin(w * 2 + 1)))
        for side, s in (("Left", 1), ("Right", -1)):
            a = rest_ankle(rig, side)
            ctl.set_foot(side, Vector((s * FOOT_X * 1.05, a.y, a.z)), yaw=s * 7, frame=f)
        p = tray0 + Vector((0.004 * shift, 0.0, 0.004 * breath))
        ctl.set_tray(p, tilt=(0.5 * breath + (FP_TILT if fp else 0.0), 0.4 * shift, 0), frame=f)
        ctl.set_hands(f, fp)
        key_skirt(ctl, f, 0, 0, sway=1.2 * shift)


def walk_foot(phase, stride=0.56, lift=0.07):
    """Return (forward offset, height, pitch, toe) for a foot at walk phase 0..1
    (0 = heel strike). In place: the stance foot slides back under the body."""
    stance = 0.6
    if phase < stance:
        u = phase / stance
        y = stride * (0.5 - u)
        pitch = -12 * max(0.0, 1 - u / 0.15)      # heel strike, toes up, rolling flat
        heel = 28 * smoothstep(0.7, 1.0, u)       # heel peels off before toe-off
        z = 0.125 * math.sin(math.radians(heel)) * 0.9
        return y, z, -pitch * 0 + (pitch if heel == 0 else heel), heel
    u = (phase - stance) / (1 - stance)
    y = stride * (-0.5 + u) - stride * 0.0
    y = -stride * 0.5 + stride * (u * u * (3 - 2 * u))
    z = lift * math.sin(math.pi * u) + 0.03 * (1 - u) ** 2
    pitch = 30 * (1 - u) ** 2 - 12 * smoothstep(0.75, 1.0, u)
    return y, z, pitch, 0.0


def clip_walk(ctl, n=30, fp=False, stairs=False):
    rig = ctl.rig
    tray0 = FP_TRAY if fp else TRAY_REST
    # Walk: 0.93 m/s. Stairs (17 cm risers, 28 cm treads, two steps a cycle): 0.47 m/s along,
    # 0.28 m/s up; the stance foot slides back and down by what the body gains in that time.
    stride = 0.56 if not stairs else 0.34
    for f in range(n + 1):
        t = f / n
        w = 2 * math.pi * t
        for side, s, off in (("Left", 1, 0.0), ("Right", -1, 0.5)):
            ph = (t + off) % 1.0
            y, z, pitch, toe = walk_foot(ph, stride, 0.07 if not stairs else 0.12)
            a = rest_ankle(rig, side)
            ankle = Vector((s * FOOT_X, a.y - y, a.z + z))
            if stairs:
                # Climbing: each stance foot sinks one riser per half cycle relative to the body.
                riser = 0.20
                if ph < 0.6:
                    ankle.z += riser * (1 - ph / 0.6) - riser * 0.5 + 0.02
                else:
                    u = (ph - 0.6) / 0.4
                    ankle.z += -riser * 0.5 + 0.02 + riser * 2 * smoothstep(0.0, 0.7, u) - riser * (u)
                    ankle.z += 0.05 * math.sin(math.pi * u)
                pitch *= 0.4
            ctl.set_foot(side, ankle, yaw=s * 4, pitch=-pitch if pitch < 0 else pitch, frame=f,
                         toe=-toe if toe else 0.0)
        # Pelvis: down at contact, up at passing; sways over the stance foot.
        bob = -0.022 * math.cos(2 * w) - 0.008
        if stairs:
            bob = -0.02 * math.cos(2 * w) - 0.035
        sway = 0.018 * math.sin(w)
        lean = 3.0 if not stairs else 9.0
        key_body(ctl, f, hips=(sway, -0.01, bob), hip_rot=(lean * 0.3, 2.5 * math.sin(w), 5 * math.cos(w)),
                 spine=(lean * 0.4, -1.0 * math.sin(w), -3 * math.cos(w)),
                 chest=(lean * 0.3 + 0.8 * math.cos(2 * w), 0, -2.5 * math.cos(w)),
                 neck=(-lean * 0.4, 0, 1.0 * math.cos(w)), head=(-lean * 0.4, -0.6 * math.sin(w), 0.5 * math.cos(w)))
        # The tray rides with the chest, a little lag and a gentle bob.
        p = tray0 + Vector((0.6 * sway, -0.01 if not stairs else -0.03, 0.6 * bob + 0.004 * math.cos(2 * w - 0.6) + (0.012 if stairs else 0)))
        ctl.set_tray(p, tilt=(0.6 * math.sin(2 * w - 0.8) + (FP_TILT if fp else 0.0), 0.8 * math.sin(w - 0.5), 0), frame=f)
        ctl.set_hands(f, fp)
        (sl, sr), (pl, pr) = thigh_swing(rig, f)
        key_skirt(ctl, f, sl, sr, sway=-2.5 * math.sin(w - 0.6), cap=30.0 if stairs else 24.0, spread_l=pl, spread_r=pr)


def clip_turn(ctl, n=36, direction=1):
    """Turn 90 degrees on the spot in two small steps. direction 1 = to her left."""
    rig = ctl.rig
    yaw_end = 90 * direction
    first, second = ("Left", "Right") if direction > 0 else ("Right", "Left")
    starts, ends = {}, {}
    for side, s in (("Left", 1), ("Right", -1)):
        a = rest_ankle(rig, side)
        starts[side] = Vector((s * FOOT_X, a.y, a.z))
        ends[side] = eul(z=yaw_end) @ starts[side]
    for f in range(n + 1):
        t = f / n
        yaw = yaw_end * smoothstep(0.05, 0.85, t)
        for side, (t0, t1) in ((first, (0.05, 0.45)), (second, (0.40, 0.85))):
            u = smoothstep(t0, t1, t)
            p = starts[side].lerp(ends[side], u)
            p.z += 0.05 * math.sin(math.pi * u)
            fyaw = (7 if side == "Left" else -7) + yaw_end * u
            ctl.set_foot(side, p, yaw=fyaw, pitch=8 * math.sin(math.pi * u), frame=f)
        # The body leads the feet; Root carries the turn for root motion.
        lead = yaw_end * 0.12 * math.sin(math.pi * t)
        key_body(ctl, f, hips=(0, 0, -0.012 * math.sin(math.pi * t)), hip_rot=(0, 0, 0),
                 spine=(0, 0, lead * 0.3), chest=(0, 0, lead * 0.3), neck=(0, 0, lead * 0.2),
                 head=(0, 0, lead * 0.5), root_yaw=yaw)
        wob = math.sin(math.pi * 2 * t) * (1 - t)
        p = eul(z=yaw) @ TRAY_REST
        ctl.set_tray(p, tilt=(0.6 * wob, -1.5 * wob * direction, 0), yaw=yaw, frame=f)
        ctl.set_hands(f)
        (sl, sr), (pl, pr) = thigh_swing(rig, f)
        key_skirt(ctl, f, sl, sr, sway=-6 * direction * math.sin(math.pi * t), spread_l=pl, spread_r=pr)


def clip_listen(ctl, n=24):
    """First person: settle into a lean, tray drawn in close, as if overhearing. Holds the end."""
    rig = ctl.rig
    for f in range(n + 1):
        u = smoothstep(0, 1, f / n)
        key_body(ctl, f, hips=(0, 0, -0.004 * u), spine=(3 * u, 0, 0), chest=(4 * u, -3 * u, 0),
                 neck=(2 * u, 0, -4 * u), head=(3 * u, 0, -6 * u))
        for side, s in (("Left", 1), ("Right", -1)):
            a = rest_ankle(rig, side)
            ctl.set_foot(side, Vector((s * FOOT_X, a.y, a.z)), yaw=s * 7, frame=f)
        p = FP_TRAY.lerp(FP_TRAY + Vector((0.05, 0.10, -0.07)), u)
        ctl.set_tray(p, tilt=(FP_TILT, 2 * u, 8 * u), frame=f)
        ctl.set_hands(f, True)
        key_skirt(ctl, f, 0, 0)


def clip_wobble(ctl, n=45):
    """First person: the tray tips, she catches it, it settles (one shot, ends at idle)."""
    rig = ctl.rig
    for f in range(n + 1):
        t = f / n
        d = math.exp(-4.0 * t) * math.sin(2 * math.pi * 3.0 * t)
        e = math.exp(-4.0 * t) * math.sin(2 * math.pi * 2.2 * t + 0.9)
        key_body(ctl, f, spine=(0, 0, 0), chest=(1.5 * d, 0, 0))
        for side, s in (("Left", 1), ("Right", -1)):
            a = rest_ankle(rig, side)
            ctl.set_foot(side, Vector((s * FOOT_X, a.y, a.z)), yaw=s * 7, frame=f)
        p = FP_TRAY + Vector((0.025 * e, 0.0, -0.02 * abs(d)))
        ctl.set_tray(p, tilt=(FP_TILT + 7 * d, 9 * e, 0), frame=f)
        ctl.set_hands(f, True)
        key_skirt(ctl, f, 0, 0)


# ------------------------------------------------------------------ baking
CLIPS = [
    # name, builder, frames, loop, first person
    ("Idle_Tray", lambda c: clip_idle(c, 120), 120, True, False),
    ("Walk_Tray", lambda c: clip_walk(c, 30), 30, True, False),
    ("TurnLeft_Tray", lambda c: clip_turn(c, 36, 1), 36, False, False),
    ("TurnRight_Tray", lambda c: clip_turn(c, 36, -1), 36, False, False),
    ("StairsUp_Tray", lambda c: clip_walk(c, 36, stairs=True), 36, True, False),
    ("FP_Idle", lambda c: clip_idle(c, 120, fp=True), 120, True, True),
    ("FP_Walk", lambda c: clip_walk(c, 30, fp=True), 30, True, True),
    ("FP_Listen", lambda c: clip_listen(c, 24), 24, False, True),
    ("FP_TrayWobble", lambda c: clip_wobble(c, 45), 45, False, True),
]

BAKE_BONES = None


def share_twist(rig, frames, share=0.45):
    """Turns the forearms with the hands. The IK leaves the whole turn of a raised palm to the wrist, which wrings its skin
    and the wrap; here the forearm takes `share` of it from the elbow on. The hands stay where they are."""
    for f in frames:
        bpy.context.scene.frame_set(f)
        for side in ("Left", "Right"):
            arm, hand = rig.pose.bones[f"{side}LowerArm"], rig.pose.bones[f"{side}Hand"]
            rest = (arm.bone.matrix_local.inverted() @ hand.bone.matrix_local).to_quaternion()
            turn = rest @ hand.rotation_quaternion @ rest.inverted()
            angle = (2 * math.atan2(turn.y, turn.w) + math.pi) % (2 * math.pi) - math.pi
            q = Quaternion((0, 1, 0), share * angle)
            arm.rotation_quaternion = arm.rotation_quaternion @ q
            hand.rotation_quaternion = rest.inverted() @ q.inverted() @ turn @ rest
            for pb in (arm, hand):
                pb.keyframe_insert("rotation_quaternion", frame=f, group=pb.name)


def bake_clips(rig, only=None):
    add_tray_anchor(rig)
    ctl = Controls(rig)
    actions = {}
    scene = bpy.context.scene
    scene.render.fps = FPS
    for name, build, n, loop, fp in CLIPS:
        if only and name not in only:
            continue
        for o in [rig] + [o for o in bpy.data.objects if o.name.startswith("C_")]:
            if o.animation_data:
                o.animation_data.action = None
        src = bpy.data.actions.new(name + "_src")
        rig.animation_data.action = src
        for o in bpy.data.objects:
            if o.name.startswith("C_"):
                o.animation_data_create()
                o.animation_data.action = bpy.data.actions.new(f"{o.name}_{name}_src")
        pose_clear(rig)
        build(ctl)
        scene.frame_start, scene.frame_end = 0, n
        bpy.context.view_layer.objects.active = rig
        for o in bpy.context.view_layer.objects:
            o.select_set(o == rig)
        bpy.ops.object.mode_set(mode="POSE")
        bpy.ops.pose.select_all(action="SELECT")
        bpy.ops.nla.bake(frame_start=0, frame_end=n, only_selected=True, visual_keying=True,
                         clear_constraints=False, clear_parents=False, use_current_action=False,
                         bake_types={"POSE"})
        bpy.ops.object.mode_set(mode="OBJECT")
        share_twist(rig, range(n + 1))
        act = rig.animation_data.action
        act.name = name
        act.use_fake_user = True
        act["loop"] = loop
        act["first_person"] = fp
        actions[name] = act
        # Drop the authoring actions.
        for a in [a for a in bpy.data.actions if a.name.endswith("_src")]:
            bpy.data.actions.remove(a)
    for o in bpy.data.objects:
        if o.name.startswith("C_") and o.animation_data:
            o.animation_data.action = None
    ctl.remove()
    rig.animation_data.action = None
    pose_clear(rig)
    for a in bpy.data.actions:
        if a.name.startswith("C_"):
            bpy.data.actions.remove(a)
    return actions
