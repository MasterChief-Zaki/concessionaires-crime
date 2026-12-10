"""NPC idles, keyed directly as FK on the humanoid skeleton (Nadia's conventions: quaternion
keys, clips in place, 30 fps). Arms and seated legs are placed with an analytic two-bone IK,
then written as each bone's rotation relative to its parent.

    Idle_Stand   loop, standing on the origin
    Idle_Seated  loop, pelvis on the origin = the seat's centre at seat height (the NpcSeat
                 marker); the floor is 0.45 m below it

spec.POSE = dict(stand=dict(...), seat=dict(...)); each holds the posture (lean, head, hip
cock) and, per arm, a wrist target, a palm direction and a finger pose. See the specs.
"""

SEAT_Z = 0.45  # the NpcSeat markers sit on the seat: the seated clip's origin is the seat's centre
SEAT_BACK = 0.07  # the pelvis sits this far behind the seat's centre

FINGER_POSES = {
    "relaxed": {"Thumb": (8, 10, 8), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14),
                "Little": (24, 28, 14)},
    "flat": {"Thumb": (4, 4, 4), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)},
    "cigarette": {"Thumb": (10, 14, 10), "Index": (8, 14, 10), "Middle": (10, 16, 10), "Ring": (38, 50, 30),
                  "Little": (45, 55, 30)},
    "grip": {"Thumb": (5, 20, 25), "Index": (30, 40, 25), "Middle": (32, 42, 25), "Ring": (34, 44, 25),
             "Little": (36, 45, 25)},
    "clasp": {"Thumb": (10, 15, 10), "Index": (25, 30, 18), "Middle": (28, 32, 18), "Ring": (30, 34, 18),
              "Little": (32, 36, 18)},
}


def world_dir(rig, bn):
    b = rig.data.bones[bn]
    return (b.tail_local - b.head_local).normalized()


def blen(rig, bn):
    b = rig.data.bones[bn]
    return (b.tail_local - b.head_local).length


def two_bone(S, W, a, b, pole):
    """Elbow (or knee) position for a chain of lengths a, b from S reaching for W."""
    d = W - S
    dist = min(d.length, (a + b) * 0.999)
    u = d.normalized()
    W = S + u * dist
    cos_a = (a * a + dist * dist - b * b) / (2 * a * dist)
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    pv = (pole - S) - u * (pole - S).dot(u)
    pv = pv.normalized() if pv.length > 1e-6 else u.orthogonal().normalized()
    return S + u * a * cos_a + pv * a * sin_a, W


def chain_rotations(rig, upper, lower, S, E, W, parent_q=Quaternion()):
    """World deltas for the two bones so they run S->E and E->W, given the parent's delta."""
    u0 = parent_q @ world_dir(rig, upper)
    q_up = u0.rotation_difference((E - S).normalized()) @ parent_q
    l0 = q_up @ world_dir(rig, lower)
    q_lo = l0.rotation_difference((W - E).normalized()) @ q_up
    return q_up, q_lo


def twist(q, axis, deg):
    return Quaternion(axis.normalized(), math.radians(deg)) @ q


def key_rel(rig, bn, q_world, q_parent, frame):
    """Keys bone `bn` so its total world delta is q_world under a parent whose delta is q_parent."""
    key_rot(rig, bn, q_parent.inverted() @ q_world, frame)


def hand_delta(rig, side, fingers, palm):
    return hand_target_rot(rig, side, fingers, palm) @ rest_q(rig, f"{side}Hand").inverted()


class NpcPoser:
    def __init__(self, rig, info, spec):
        self.rig, self.info, self.spec = rig, info, spec
        self.lm = info["lm"]

    def body(self, frame, hips=(0, 0, 0), hip_rot=(0, 0, 0), spine=(0, 0, 0), chest=(0, 0, 0),
             neck=(0, 0, 0), head=(0, 0, 0)):
        """Spine chain as local Euler increments (Nadia's key_body); returns each bone's world delta."""
        rig = self.rig
        key_rot(rig, "Root", Quaternion(), frame)
        key_loc(rig, "Hips", hips, frame)
        q = {}
        acc = Quaternion()
        for bn, e in (("Hips", hip_rot), ("Spine", spine), ("Chest", chest), ("UpperChest", [c * 0.6 for c in chest]),
                      ("Neck", neck), ("Head", head)):
            local = eul(*e)
            key_rot(rig, bn, local, frame)
            # key_rot's rotation is about the bone's rest axes in armature space.
            acc = acc @ local
            q[bn] = acc.copy()
        return q

    def arm(self, frame, side, q_chest, W, palm, fingers_dir, hand="relaxed", pole=None, twist_deg=0.0):
        rig = self.rig
        s = 1 if side == "Left" else -1
        key_rot(rig, f"{side}Shoulder", Quaternion(), frame)
        # The shoulder joint moves with the chest.
        S0 = rig.data.bones[f"{side}UpperArm"].head_local
        chest_head = rig.data.bones["UpperChest"].head_local
        S = chest_head + q_chest @ (S0 - chest_head) + self._hips_off
        a, b = blen(rig, f"{side}UpperArm"), blen(rig, f"{side}LowerArm")
        pole = pole if pole is not None else S + Vector((s * 0.25, 0.35, -0.2))
        E, W = two_bone(S, W, a, b, pole)
        q_up, q_lo = chain_rotations(rig, f"{side}UpperArm", f"{side}LowerArm", S, E, W, q_chest)
        if twist_deg:
            q_lo = twist(q_lo, W - E, twist_deg * s)
        key_rel(rig, f"{side}UpperArm", q_up, q_chest, frame)
        key_rel(rig, f"{side}LowerArm", q_lo, q_up, frame)
        q_h = hand_delta(rig, side, fingers_dir, palm)
        key_rel(rig, f"{side}Hand", q_h, q_lo, frame)
        key_fingers(rig, side, FINGER_POSES[hand], frame, spread=4)
        return W

    def legs_standing(self, frame, q_hips, feet_yaw=6.0):
        rig = self.rig
        for side, s in (("Left", 1), ("Right", -1)):
            # Undo the pelvis rotation at the hip so the legs stay planted, with a slight turn-out.
            q_leg = eul(z=s * feet_yaw)
            key_rel(rig, f"{side}UpperLeg", q_leg, q_hips, frame)
            key_rot(rig, f"{side}LowerLeg", Quaternion(), frame)
            key_rot(rig, f"{side}Foot", Quaternion(), frame)
            key_rot(rig, f"{side}Toes", Quaternion(), frame)

    def legs_seated(self, frame, q_hips, spread=0.11, shin_fwd=0.10, cross=None):
        rig = self.rig
        for side, s in (("Left", 1), ("Right", -1)):
            P0 = rig.data.bones[f"{side}UpperLeg"].head_local
            hips_head = rig.data.bones["Hips"].head_local
            P = hips_head + q_hips @ (P0 - hips_head) + self._hips_off
            a, b = blen(rig, f"{side}UpperLeg"), blen(rig, f"{side}LowerLeg")
            ankle_rest = rig.data.bones[f"{side}Foot"].head_local
            # Knee above the ankle (a little behind it), thighs forward and slightly apart.
            A = Vector((s * spread * 1.1, P.y - math.sqrt(max(a * a - 0.0, 0.0)) * 0.98 - shin_fwd, ankle_rest.z))
            kz = A.z + b * 0.995
            dz = kz - P.z
            dy = math.sqrt(max(a * a - dz * dz - (s * spread - P.x) ** 2, 1e-4))
            K = Vector((s * spread, P.y - dy, kz))
            A = Vector((s * spread * 1.05, K.y - shin_fwd, ankle_rest.z))
            K, A = two_bone(P, A, a, b, K + Vector((0, -0.3, 0.3)))
            q_ul, q_ll = chain_rotations(rig, f"{side}UpperLeg", f"{side}LowerLeg", P, K, A, q_hips)
            key_rel(rig, f"{side}UpperLeg", q_ul, q_hips, frame)
            key_rel(rig, f"{side}LowerLeg", q_ll, q_ul, frame)
            # Foot flat on the floor, turned out a touch.
            key_rel(rig, f"{side}Foot", eul(z=s * 8), q_ll, frame)
            key_rot(rig, f"{side}Toes", Quaternion(), frame)
        return K

    def thigh_point(self, side, k=0.55, up=0.07, inward=0.02):
        """A point on top of the seated thigh, k of the way from hip to knee."""
        P, K = self._thigh[side]
        s = 1 if side == "Left" else -1
        return P.lerp(K, k) + Vector((-s * inward, 0, up))


def resolve(v, lm, H, extra=None):
    """Pose targets in the specs are tuples; strings name landmarks: ('chest', dx, dy, dz)."""
    if isinstance(v, Vector):
        return v
    base = v[0]
    if isinstance(base, str):
        ref = {"chest": Vector((0, -0.0, lm["chest_z"])), "hip": Vector((0, 0, lm["hip_z"])),
               "neck": Vector((0, 0, lm["neck_z"]))}[base]
        if extra and base in extra:
            ref = extra[base]
        return ref + Vector(v[1:])
    return Vector(v)


def clip_npc(poser, n, seated):
    rig, spec, lm = poser.rig, poser.spec, poser.lm
    P = spec.POSE["seat" if seated else "stand"]
    H = spec.HEIGHT
    rest_hip = (rig.data.bones["LeftUpperLeg"].head_local + rig.data.bones["RightUpperLeg"].head_local) * 0.5
    for f in range(n + 1):
        rig.pose.bones["Root"].location = (0, 0, 0)
        t = f / n
        w = 2 * math.pi * t
        breath = math.sin(w * P.get("breaths", 2))
        shift = math.sin(w)
        slow = math.sin(w + 1.3)
        lean = P.get("lean", 0.0)
        cock = P.get("cock", 0.0)
        if seated:
            target = Vector((0, SEAT_BACK, SEAT_Z + 0.095))
            off = target - rest_hip
            hips = (off.x + 0.003 * shift, off.y, off.z)
            hip_rot = (P.get("pelvis", -6.0), 0.6 * shift, 0)
        else:
            hips = (0.010 * shift * P.get("sway", 1.0) + cock * 0.012, 0.0, -0.004 - abs(cock) * 0.006)
            hip_rot = (0, 1.2 * shift * P.get("sway", 1.0), -cock * 4.0)
        poser._hips_off = Vector(hips)
        hd = P.get("head", (0, 0, 0))
        q = poser.body(f, hips=hips, hip_rot=hip_rot,
                       spine=(lean * 0.5 + 0.5 * breath, -0.6 * shift - hip_rot[1] * 0.6, cock * 2.0),
                       chest=(lean * 0.5 + 0.8 * breath, -0.3 * shift, cock * 1.5),
                       neck=(P.get("neck", 0.0), 0.3 * shift, 0),
                       head=(hd[0] - 0.4 * breath, hd[1] + 2.0 * slow * P.get("look", 1.0), hd[2] + 0.5 * slow))
        if seated:
            poser.legs_seated(f, q["Hips"], P.get("spread", 0.11), P.get("shin_fwd", 0.10))
            # Thigh tops for the hands.
            poser._thigh = {}
            for side in ("Left", "Right"):
                pb = rig.pose.bones
                bpy.context.view_layer.update()
                hp = rig.matrix_world @ pb[f"{side}UpperLeg"].head
                kp = rig.matrix_world @ pb[f"{side}LowerLeg"].head
                poser._thigh[side] = (hp, kp)
        else:
            poser.legs_standing(f, q["Hips"], P.get("feet_yaw", 6.0))
        bpy.context.view_layer.update()
        extra = {}
        if seated:
            extra = {"thighL": poser.thigh_point("Left"), "thighR": poser.thigh_point("Right")}
        for side in ("Left", "Right"):
            A = P["arms"][side]
            Wt = A["wrist"]
            if isinstance(Wt, str):
                W = extra[Wt].copy()
            else:
                W = resolve(Wt, lm, H)
                W = W + poser._hips_off * (1.0 if seated else 0.6)
            mv = A.get("move", (0, 0, 0))
            W = W + Vector(mv) * math.sin(w * A.get("move_rate", 1) + A.get("move_phase", 0.0)) + Vector((0, 0, 0.003 * breath))
            pole = resolve(A["pole"], lm, H) if A.get("pole") else None
            poser.arm(f, side, q["UpperChest"], W, Vector(A.get("palm", (0, 0, -1))), Vector(A.get("fingers", (0, -0.2, -1))),
                      A.get("hand", "relaxed"), pole, A.get("twist", 0.0))
        key_loc(rig, "Root", (0, 0, -SEAT_Z if seated else 0.0), f)


def bake_npc_clips(rig, info, spec):
    """Keys the clips straight onto the rig (no constraints to bake)."""
    scene = bpy.context.scene
    scene.render.fps = FPS
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    poser = NpcPoser(rig, info, spec)
    actions = {}
    for name, n, seated in (("Idle_Stand", 180, False), ("Idle_Seated", 180, True)):
        pose_clear(rig)
        act = bpy.data.actions.new(name)
        rig.animation_data.action = act
        clip_npc(poser, n, seated)
        act.use_fake_user = True
        act["loop"] = True
        actions[name] = act
        rig.animation_data.action = None
    pose_clear(rig)
    return actions
