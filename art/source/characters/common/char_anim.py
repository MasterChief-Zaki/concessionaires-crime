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


def rig_landmarks(info):
    """The heights the poses refer to, from the rig alone: for a saved build, whose skin under the clothes is gone."""
    rig = info["rig"]
    info["lm"] = {
        "hip_z": bone_head(rig, "LeftUpperLeg").z,
        "neck_z": bone_head(rig, "Neck").z,
        "head_z": bone_head(rig, "Head").z,
        "chest_z": bone_head(rig, "UpperChest").z,
        "spine_z": bone_head(rig, "Spine").z,
        "shoulder_l": bone_head(rig, "LeftUpperArm"),
    }
    return info["lm"]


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

    def arm(self, frame, side, q_chest, W, palm, fingers_dir, hand="relaxed", pole=None, twist_deg=0.0, shrug=0.0):
        rig = self.rig
        s = 1 if side == "Left" else -1
        # A shrug turns the shoulder bone up about the body's front-back axis; the arm hangs from where it lands.
        q_sh_local = Quaternion(Vector((0, 1, 0)), math.radians(shrug * s)) if shrug else Quaternion()
        key_rot(rig, f"{side}Shoulder", q_sh_local, frame)
        q_sh = q_chest @ q_sh_local
        # The shoulder joint moves with the chest.
        S0 = rig.data.bones[f"{side}UpperArm"].head_local
        sh_head = rig.data.bones[f"{side}Shoulder"].head_local
        chest_head = rig.data.bones["UpperChest"].head_local
        S_sh = chest_head + q_chest @ (sh_head - chest_head)
        S = S_sh + q_sh @ (S0 - sh_head) + self._hips_off
        a, b = blen(rig, f"{side}UpperArm"), blen(rig, f"{side}LowerArm")
        pole = pole if pole is not None else S + Vector((s * 0.25, 0.35, -0.2))
        E, W = two_bone(S, W, a, b, pole)
        q_up, q_lo = chain_rotations(rig, f"{side}UpperArm", f"{side}LowerArm", S, E, W, q_sh)
        if twist_deg:
            q_lo = twist(q_lo, W - E, twist_deg * s)
        key_rel(rig, f"{side}UpperArm", q_up, q_sh, frame)
        key_rel(rig, f"{side}LowerArm", q_lo, q_up, frame)
        q_h = hand_delta(rig, side, fingers_dir, palm)
        key_rel(rig, f"{side}Hand", q_h, q_lo, frame)
        key_fingers(rig, side, FINGER_POSES[hand], frame, spread=4)
        return W

    def legs_standing(self, frame, q_hips, feet_yaw=6.0):
        rig = self.rig
        for side, s in (("Left", 1), ("Right", -1)):
            # Undo the pelvis rotation at the hip so the legs stay planted, with a slight turn-out.
            # The rest legs splay outwards. Bring the dinner shoes back under the hips.
            inset = self.spec.POSE["stand"].get("inset", 0)
            q_leg = eul(y=s * inset, z=s * feet_yaw)
            key_rel(rig, f"{side}UpperLeg", q_leg, q_hips, frame)
            key_rot(rig, f"{side}LowerLeg", Quaternion(), frame)
            key_rel(rig, f"{side}Foot", eul(z=s * feet_yaw), q_leg, frame)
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

    def thigh_point(self, side, k=0.62, up=0.09, inward=-0.025):
        """A point on top of the seated thigh, k of the way from hip to knee. The wrist rests a little outside the
        thigh's centre line (negative inward) and towards the knee, so the fingers lie over the thigh and never
        drop between the legs. spec.POSE["seat"]["lap"] overrides k, up and inward (a full skirt needs more up)."""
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


def clip_npc(poser, n, seated, act=None):
    """The idle; with `act`, a one-off clip of the same length laid over it: act(t) for t in 0..1 returns offsets
    (see ACTING_CLIPS). The idle's sway then runs at its own pace (a 180-frame cycle) rather than looping the clip."""
    rig, spec, lm = poser.rig, poser.spec, poser.lm
    P = spec.POSE["seat" if seated else "stand"]
    H = spec.HEIGHT
    rest_hip = (rig.data.bones["LeftUpperLeg"].head_local + rig.data.bones["RightUpperLeg"].head_local) * 0.5
    for f in range(n + 1):
        rig.pose.bones["Root"].location = (0, 0, 0)
        t = f / n
        w = 2 * math.pi * (t if act is None else f / 180.0)
        x = act(t) if act else {}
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
            hips = (0.010 * shift * P.get("sway", 1.0) + cock * 0.012, 0.0, P.get("up", 0.0) - 0.004 - abs(cock) * 0.006)
            hip_rot = (0, 1.2 * shift * P.get("sway", 1.0), -cock * 4.0)
        hx = x.get("hips", (0, 0, 0))
        hips = (hips[0] + hx[0], hips[1] + hx[1], hips[2] + hx[2])
        poser._hips_off = Vector(hips)
        hd = P.get("head", (0, 0, 0))
        xh, xs, xc = x.get("head", (0, 0, 0)), x.get("spine", (0, 0, 0)), x.get("chest", (0, 0, 0))
        q = poser.body(f, hips=hips, hip_rot=hip_rot,
                       spine=(lean * 0.5 + 0.5 * breath + xs[0], -0.6 * shift - hip_rot[1] * 0.6 + xs[1], cock * 2.0 + xs[2]),
                       chest=(lean * 0.5 + 0.8 * breath + xc[0], -0.3 * shift + xc[1], cock * 1.5 + xc[2]),
                       neck=(P.get("neck", 0.0) + xh[0] * 0.35, 0.3 * shift + xh[1] * 0.35, xh[2] * 0.35),
                       head=(hd[0] - 0.4 * breath + xh[0] * 0.65, hd[1] + 2.0 * slow * P.get("look", 1.0) + xh[1] * 0.65,
                             hd[2] + 0.5 * slow + xh[2] * 0.65))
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
            lap = P.get("lap", {})
            extra = {"thighL": poser.thigh_point("Left", **lap), "thighR": poser.thigh_point("Right", **lap)}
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
            palm, fingers = Vector(A.get("palm", (0, 0, -1))), Vector(A.get("fingers", (0, -0.2, -1)))
            g = x.get("arms", {}).get(side)
            if g:
                # The gesture's wrist target is relative to the chest (or the thigh when seated), blended in by k.
                k = g["k"]
                if g.get("at") in extra:
                    Wg = extra[g["at"]] + Vector(g["wrist"])
                else:
                    Wg = Vector((0, 0, lm["chest_z"])) + Vector(g["wrist"]) + poser._hips_off * 0.6
                W = W.lerp(Wg, k)
                if g.get("palm"):
                    palm = palm.lerp(Vector(g["palm"]), k).normalized()
                if g.get("fingers"):
                    fingers = fingers.lerp(Vector(g["fingers"]), k).normalized()
                if g.get("pole"):
                    pole = (pole if pole is not None else W + Vector(((1 if side == "Left" else -1) * 0.3, 0.3, -0.25))).lerp(
                        resolve(g["pole"], lm, H), k)
            poser.arm(f, side, q["UpperChest"], W, palm, fingers, A.get("hand", "relaxed"), pole, A.get("twist", 0.0),
                      x.get("shrug", 0.0))
        key_loc(rig, "Root", (0, 0, -SEAT_Z if seated else 0.0), f)


def bake_npc_clips(rig, info, spec, layers=None, poser=None):
    """Keys the clips straight onto the rig (no constraints to bake): the two idles, then the acting clips, which come from
    layers(name, style), acting_layer unless told otherwise; so does the poser, NpcPoser."""
    scene = bpy.context.scene
    scene.render.fps = FPS
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    for a in list(bpy.data.actions):
        if a.name.split(".")[0] in ("Idle_Stand", "Idle_Seated") or a.name.split(".")[0] in ACTING_CLIPS:
            bpy.data.actions.remove(a)
    poser = poser or NpcPoser(rig, info, spec)
    actions = {}
    style = getattr(spec, "ACTING", {})
    clips = [(name, 180, seated, None) for name, seated in (("Idle_Stand", False), ("Idle_Seated", True))]
    clips += [(name, n, seated, (layers or acting_layer)(name, style)) for name, (n, seated) in ACTING_CLIPS.items()]
    for name, n, seated, layer in clips:
        pose_clear(rig)
        act = bpy.data.actions.new(name)
        rig.animation_data.action = act
        clip_npc(poser, n, seated, layer)
        act.use_fake_user = True
        act["loop"] = layer is None
        actions[name] = act
        rig.animation_data.action = None
    pose_clear(rig)
    return actions


# ------------------------------------------------------------------ acting
# One-off clips laid over the idle, in place, upper body (the game plays them through an upper-body filter):
# name -> (frames at 30 fps, seated). Every rig carries all of them; spec.ACTING scales them to the persona.
ACTING_CLIPS = {
    "Talk_A": (66, False), "Talk_B": (60, False), "Talk_C": (72, False), "Nod": (36, False), "Shrug": (48, False),
    "Talk_Seated_A": (60, True), "Talk_Seated_B": (60, True), "Nod_Seated": (36, True),
    "Idle_Stand_Shift": (120, False), "Idle_Stand_LookAway": (105, False),
    "Idle_Seated_Shift": (120, True), "Idle_Seated_Adjust": (105, True),
}


def envelope(t, rise=0.28, fall=0.34):
    """0 at both ends, eased up over `rise` and down over the last `fall` of the clip."""
    def ease(u):
        u = min(1.0, max(0.0, u))
        return u * u * (3 - 2 * u)
    return ease(t / rise) * ease((1 - t) / fall)


def acting_layer(name, style):
    """act(t) for one clip, scaled by the persona: amp (how far the hands go), head (how much the head joins in).
    Offsets are Euler degrees about the armature's axes: x pitches (positive nods forward), y rolls, z turns."""
    amp = style.get("amp", 1.0)
    head = style.get("head", 1.0)
    lift = style.get("chin", 0.0)  # a haughty chin carried through every gesture (negative x lifts the head)

    def talk(side, wrist, palm, beat_deg, fingers=(0, -1, 0.15)):
        s = 1 if side == "Left" else -1

        def f(t):
            k = envelope(t)
            beat = math.sin(2 * math.pi * 2 * t) * k
            return {"arms": {side: {"k": k * min(1.0, amp), "wrist": (s * wrist[0] * amp, wrist[1] * amp, wrist[2] + 0.012 * beat),
                                    "palm": (s * palm[0], palm[1], palm[2]), "fingers": (s * fingers[0], fingers[1], fingers[2])}},
                    "head": ((beat_deg * beat - lift * k) * head, s * 2.0 * k * head, s * 4.0 * k * head),
                    "chest": (0, 0, s * 3.0 * k * amp)}
        return f

    def seated(side, palm):
        s = 1 if side == "Left" else -1

        def f(t):
            k = envelope(t)
            beat = math.sin(2 * math.pi * 2 * t) * k
            return {"arms": {side: {"k": k * min(1.0, amp), "at": "thighL" if side == "Left" else "thighR",
                                    "wrist": (s * 0.03 * amp, -0.11 * amp, 0.13 * amp + 0.01 * beat),
                                    "palm": (s * palm[0], palm[1], palm[2]), "fingers": (s * 0.15, -1.0, 0.2)}},
                    "head": ((2.5 * beat - lift * k) * head, 0, s * 3.0 * k * head),
                    "chest": (-1.5 * k, 0, s * 2.0 * k)}
        return f

    if name == "Talk_A":
        # The right hand opens forward at the waist, palm up, with a small beat on the words.
        return talk("Right", (0.17, -0.27, -0.13), (0.25, -0.1, 0.95), 2.5)
    if name == "Talk_B":
        # The left hand turns out to the side, palm up and open.
        return talk("Left", (0.24, -0.2, -0.16), (0.45, -0.2, 0.85), 2.0, fingers=(0.35, -0.95, 0.1))
    if name == "Talk_C":
        def f(t):
            k = envelope(t)
            beat = math.sin(2 * math.pi * 2.5 * t) * k
            arms = {}
            for side, s in (("Left", 1), ("Right", -1)):
                arms[side] = {"k": k * min(1.0, amp), "wrist": (s * 0.2 * amp, -0.25 * amp, -0.15 + 0.01 * beat),
                              "palm": (s * 0.35, -0.1, 0.9), "fingers": (s * 0.25, -1.0, 0.1)}
            return {"arms": arms, "head": ((2.0 * beat - lift * k) * head, 0, 0), "chest": (-1.0 * k * amp, 0, 0)}
        return f
    if name in ("Nod", "Nod_Seated"):
        # The same nod standing or seated: baked for each posture, so a seated nod keeps the body in the chair.
        def f(t):
            k = envelope(t, 0.2, 0.3)
            return {"head": ((7.0 * math.sin(2 * math.pi * 1.5 * t) * k - lift * k) * head, 0, 0)}
        return f
    if name == "Shrug":
        def f(t):
            k = envelope(t, 0.3, 0.4)
            arms = {}
            for side, s in (("Left", 1), ("Right", -1)):
                arms[side] = {"k": k * min(1.0, amp) * 0.8, "wrist": (s * 0.26 * amp, -0.16, -0.2),
                              "palm": (s * 0.5, -0.2, 0.85), "fingers": (s * 0.4, -0.95, 0.0)}
            return {"arms": arms, "shrug": 9.0 * k * amp, "head": (-lift * k, 7.0 * k * head, 0)}
        return f
    if name == "Talk_Seated_A":
        return seated("Right", (0.2, -0.1, 0.95))
    if name == "Talk_Seated_B":
        return seated("Left", (0.35, -0.1, 0.9))
    if name == "Idle_Stand_Shift":
        def f(t):
            k = envelope(t, 0.35, 0.4)
            return {"hips": (0.022 * k, 0, -0.003 * k), "spine": (0, -2.0 * k, 0), "chest": (0, -1.5 * k, 0),
                    "head": (0, 2.5 * k, 0)}
        return f
    if name == "Idle_Stand_LookAway":
        def f(t):
            k = envelope(t, 0.3, 0.35)
            return {"head": (3.0 * k, 0, 24.0 * k * head), "chest": (0, 0, 4.0 * k)}
        return f
    if name == "Idle_Seated_Shift":
        def f(t):
            k = envelope(t, 0.35, 0.4)
            return {"spine": (3.0 * k, 0, 1.5 * k), "chest": (2.0 * k, 0, 3.0 * k), "head": (-2.0 * k, 0, -8.0 * k * head)}
        return f
    if name == "Idle_Seated_Adjust":
        def f(t):
            k = envelope(t, 0.3, 0.35)
            # The right hand crosses to the far thigh, kept well out from the lap's centre.
            return {"arms": {"Right": {"k": k * 0.8, "at": "thighL", "wrist": (0.06, -0.04, 0.05),
                                       "palm": (0.3, 0, -0.95), "fingers": (0.6, -0.8, -0.1)}},
                    "head": (9.0 * k, 0, 6.0 * k)}
        return f
    raise KeyError(name)
