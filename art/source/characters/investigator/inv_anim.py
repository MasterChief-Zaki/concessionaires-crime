"""His clips: the cast's two idles and acting clips in his own manner (../common/char_anim.py keys them), a check of the
watch, and a walk at the first-person controller's stroll, 2.2 m/s. The coat's skirt is solved for every frame so that no
leg comes through it. Exec'd by build_investigator.py."""

# The thumb set against the first two fingers, 8 mm apart: (flex, across the palm, roll), then its two joints. A fourth
# number on a finger spreads it.
FINGER_POSES["pencil"] = {
    "Thumb": ((11.6, 27.8, -54.3), 14.8, 0.0),
    "Index": (39.7, 25.1, 6.9, 4.1),
    "Middle": (53.1, 31.3, 5.0, 3.3),
    "Ring": (62, 52, 26, 1.0),
    "Little": (66, 54, 28, -3.0),
}

WALK_SPEED = 2.2  # m/s, FirstPersonWalker.WalkSpeed
WALK_FRAMES = 23
EXTRA_CLIPS = ("Idle_Stand_Watch", "Walk")


_cast_key_fingers = key_fingers


def key_fingers(rig, side, curls, frame, spread=0.0):
    """The cast's curls, and grips that need the thumb to cross the palm."""
    plain = {k: v for k, v in curls.items() if len(v) == 3 and not isinstance(v[0], tuple)}
    _cast_key_fingers(rig, side, plain, frame, spread)
    _, a0, n0 = hand_frames(rig, side)
    s = 1 if side == "Right" else -1
    for fing, v in curls.items():
        if fing in plain:
            continue
        thumb = fing == "Thumb"
        pad = -Vector(HandFrame(rig, side).dorsal[fing])
        for k, seg in enumerate(SEGS["Thumb"] if thumb else SEGS["default"]):
            b = rig.data.bones[f"{side}{fing}{seg}"]
            fd = (b.tail_local - b.head_local).normalized()
            turn = lambda axis, deg: Quaternion(axis.normalized(), math.radians(deg))
            if thumb and k == 0:
                q = turn(fd.cross(n0), v[0][0]) @ turn(fd.cross(-a0), v[0][1]) @ turn(fd, v[0][2] * s)
            elif thumb:
                q = turn(fd.cross(pad), v[k])
            else:
                q = turn(fd.cross(n0), v[k])
                if k == 0:
                    q = turn(n0, v[3] * s) @ q
            key_rot(rig, b.name, q, frame)


# A hanging hand with the fingers together, the thumb beside them.
FINGER_POSES["relaxed"] = {
    "Thumb": ((5, 24, -20), 10, 14),
    "Index": (15, 21, 11, 10.0),
    "Middle": (19, 25, 13, 2.0),
    "Ring": (23, 29, 15, -4.5),
    "Little": (27, 31, 16, -12.0),
}
# Laid over the thigh: the coat rises to a crest there, so the palm rolls inward and the outer fingers lie flat.
FINGER_POSES["lap"] = {
    "Thumb": ((8, 9, -20), 13, 13),
    "Index": (12, 18, 8.5, 6.0),
    "Middle": (7.5, 11.5, 5.5, 1.0),
    "Ring": (2.5, 4, 2, -4.0),
    "Little": (4, 6.5, 3, -9.0),
}


def turn_own(rig, name, deg, frame):
    """Turns a prop bone about its own length."""
    pb = rig.pose.bones[name]
    pb.rotation_mode = "QUATERNION"
    a = math.radians(deg) * 0.5
    pb.rotation_quaternion = (math.cos(a), 0.0, math.sin(a), 0.0)
    pb.keyframe_insert("rotation_quaternion", frame=frame, group=name)


# ------------------------------------------------------------------ his manner
def inv_layer(name, style):
    """His own version of the acting clips: he talks with the pencil hand, small and below the chest, and keeps the
    other down."""
    amp, head = style.get("amp", 1.0), style.get("head", 1.0)

    def right(k, wrist, palm, fingers, **more):
        return dict({"arms": {"Right": {"k": k, "wrist": wrist, "palm": palm, "fingers": fingers}}}, **more)

    if name == "Talk_A":  # the pencil marks two points in the air

        def f(t):
            k = envelope(t)
            beat = math.sin(2 * math.pi * 2 * t) * k
            return right(
                k * amp,
                (-0.16, -0.315, -0.125 + 0.022 * beat),
                (0.55, 0.45, 0.45),
                (0.45, -0.85, 0.22),
                head=(3.0 * beat * head, -1.5 * k, 3.0 * k * head),
                chest=(0.5 * k, 0, -2.0 * k),
            )

        return f
    if name == "Talk_B":  # turns the hand over, as if offering the point

        def f(t):
            k = envelope(t, 0.3, 0.4)
            beat = math.sin(2 * math.pi * 1.5 * t) * k
            return right(
                k * amp,
                (-0.215, -0.290, -0.170 + 0.010 * beat),
                (0.40, 0.05, 0.92),
                (0.10, -1.0, 0.10),
                head=((2.0 * beat + 1.5 * k) * head, 3.0 * k * head, -3.0 * k * head),
                chest=(0, 0, 1.5 * k),
            )

        return f
    if name == "Talk_C":  # three small taps, each lower

        def f(t):
            k = envelope(t, 0.22, 0.3)
            tap = (0.5 - 0.5 * math.cos(2 * math.pi * 3 * t)) * k
            return right(
                k * amp,
                (-0.125, -0.320, -0.120 - 0.030 * tap),
                (0.50, 0.70, 0.20),
                (0.70, -0.65, 0.10),
                head=((1.0 + 3.5 * tap) * k * head, 0, 1.5 * k),
                chest=(1.2 * k, 0, 0),
            )

        return f
    if name in ("Nod", "Nod_Seated"):  # one short dip

        def f(t):
            u = math.sin(math.pi * min(1.0, t / 0.72)) ** 2 if t < 0.72 else 0.0
            return {"head": (9.0 * u * head, 0, 0), "chest": (0.6 * u, 0, 0)}

        return f
    if name == "Idle_Stand_Shift":  # 10 mm on to the other foot and back

        def f(t):
            k = envelope(t, 0.35, 0.4)
            return {
                "hips": (0.010 * k, 0, -0.003 * k),
                "spine": (0, -1.0 * k, 0),
                "chest": (0, -0.6 * k, 0),
                "head": (0, 1.6 * k, 2.0 * k),
            }

        return f
    if name == "Idle_Stand_LookAway":  # quick to look, slow to come back

        def f(t):
            k = envelope(t, 0.20, 0.50)
            return {"head": (2.0 * k, 0, 25.0 * k), "chest": (0, 0, 4.0 * k)}

        return f
    if name == "Idle_Seated_Adjust":  # looks down and smooths the damp coat along his thigh

        def f(t):
            k = envelope(t, 0.3, 0.35)
            return {
                "arms": {
                    "Left": {
                        "k": k,
                        "at": "thighL",
                        "wrist": (-0.004, -0.060, 0.018),
                        "palm": (-0.43, 0.03, -1),
                        "fingers": (-0.35, -1, -0.10),
                    }
                },
                "head": (11.0 * k, 0, 8.0 * k),
                "chest": (2.0 * k, 0, 1.0 * k),
            }

        return f
    if name == "Talk_Seated_B":  # the left hand turns up off his thigh, the short way round

        def f(t):
            k = envelope(t)
            beat = math.sin(2 * math.pi * 2 * t) * k
            return {
                "arms": {
                    "Left": {
                        "k": k * amp,
                        "at": "thighL",
                        "wrist": (0.024, -0.088, 0.104 + 0.010 * beat),
                        "palm": (-0.62, -0.05, 0.72),
                        "fingers": (-0.10, -1.0, 0.16),
                    }
                },
                "head": (2.5 * beat * head, 0, 3.0 * k * head),
                "chest": (-1.5 * k, 0, 2.0 * k),
            }

        return f
    if name == "Idle_Stand_Watch":  # the left wrist comes up, he reads it, and lets it fall

        def f(t):
            k = envelope(t, 0.26, 0.30)
            arc = 1 - k  # out round the coat on the way up and down
            return {
                "arms": {
                    "Left": {
                        "k": k,
                        "wrist": (0.105 + 0.16 * arc, -0.345 - 0.20 * arc, -0.045),
                        "palm": (0.12, -0.52, -0.85),
                        "fingers": (-0.97, -0.24, 0.02),
                        "pole": (0.62, 0.05, 0.98),
                    },
                    "Right": {
                        "k": k,
                        "wrist": (-0.265, -0.215, -0.205),
                        "palm": (0.80, 0.45, 0.10),
                        "fingers": (0.20, -0.95, -0.12),
                        "pole": (-0.46, 0.22, 0.92),
                    },
                },
                "head": (24.0 * envelope(t, 0.18, 0.40), 0, 9.0 * k),
                "chest": (1.5 * k, 0, 1.5 * k),
                "read": k,
            }

        return f
    return acting_layer(name, style)


# ------------------------------------------------------------------ posing him
STAND_UP = 0.0075  # his hips are this much higher than the cast's, so that he stands on the floor and not in it


class InvPoser(NpcPoser):
    """The cast's poser, with feet that stay where they were put down and a left wrist he can turn up to read."""

    read = None  # how far the wrist is turned to his eyes, 0..1; None leaves it alone

    def legs_standing(self, frame, q_hips, feet_yaw=6.0):
        rig, B = self.rig, self.rig.data.bones
        inset = self.spec.POSE["stand"].get("inset", 0)
        H0 = B["Hips"].head_local
        for side, s in (("Left", 1), ("Right", -1)):
            P0, A0 = B[f"{side}UpperLeg"].head_local, B[f"{side}Foot"].head_local
            q_leg = eul(y=s * inset, z=s * feet_yaw)
            A = P0 + q_leg @ (A0 - P0)
            A.z = A0.z
            P = H0 + q_hips @ (P0 - H0) + self._hips_off
            a, b = blen(rig, f"{side}UpperLeg"), blen(rig, f"{side}LowerLeg")
            K, A = two_bone(P, A, a, b, (P + A) * 0.5 + Vector((s * 0.15, -1.0, 0.0)))
            q_ul, q_ll = chain_rotations(rig, f"{side}UpperLeg", f"{side}LowerLeg", P, K, A, q_leg)
            key_rel(rig, f"{side}UpperLeg", q_ul, q_hips, frame)
            key_rel(rig, f"{side}LowerLeg", q_ll, q_ul, frame)
            key_rel(rig, f"{side}Foot", eul(z=s * feet_yaw), q_ll, frame)
            key_rot(rig, f"{side}Toes", Quaternion(), frame)

    def arm(self, frame, side, q_chest, W, palm, fingers_dir, hand="relaxed", pole=None, twist_deg=0.0, shrug=0.0):
        W = self.within_reach(side, q_chest, W, shrug)
        W = super().arm(frame, side, q_chest, W, palm, fingers_dir, hand, pole, twist_deg, shrug)
        if side == "Left" and self.read is not None:
            self.turn_wrist(frame, self.read)
        return W

    def within_reach(self, side, q_chest, W, shrug):
        """W, drawn in a little where it is almost out of reach: an arm that comes straight stops at one height and then
        gives at the elbow all at once."""
        B = self.rig.data.bones
        joint, head = B[f"{side}Shoulder"].head_local, B[f"{side}UpperArm"].head_local
        chest = B["UpperChest"].head_local
        q = q_chest @ Quaternion(Vector((0, 1, 0)), math.radians(shrug * (1 if side == "Left" else -1)))
        S = chest + q_chest @ (joint - chest) + q @ (head - joint) + self._hips_off
        most = blen(self.rig, f"{side}UpperArm") + blen(self.rig, f"{side}LowerArm")
        far, last = (W - S).length, REACH_EASE * most
        if far <= most - last:
            return W
        return S + (W - S) * ((most - last * math.exp((most - last - far) / last)) / far)

    def turn_wrist(self, frame, k):
        """Turns the forearm about itself until the watch looks at his eyes, the hand in line with it, and the eyes down
        to the watch: k of the way."""
        rig, B, pb = self.rig, self.rig.data.bones, self.rig.pose.bones
        bpy.context.view_layer.update()
        turned = lambda n: (pb[n].matrix @ B[n].matrix_local.inverted()).to_quaternion()
        q_up, q_lo, q_h, q_head = (turned(n) for n in ("LeftUpperArm", "LeftLowerArm", "LeftHand", "Head"))
        if frame == 0:
            self._hand, self._turn = q_lo.inverted() @ q_h, 0.0
        axis = (pb["LeftHand"].head - pb["LeftLowerArm"].head).normalized()
        hub = B["WatchHour"]
        n = q_lo @ (hub.tail_local - hub.head_local).normalized()
        eyes = (pb["LeftEye"].head + pb["RightEye"].head) * 0.5
        e = (eyes - pb["WatchHour"].head).normalized()
        turn = math.atan2(axis.dot(n.cross(e)), n.dot(e) - n.dot(axis) * e.dot(axis))
        self._turn += math.remainder(turn - self._turn, 2 * math.pi)
        q_lo = Quaternion(axis, self._turn * k) @ q_lo
        key_rel(rig, "LeftLowerArm", q_lo, q_up, frame)
        key_rot(rig, "LeftHand", self._hand.slerp(READ_HAND, k), frame)
        look = q_head.inverted() @ -e
        down = math.degrees(math.atan2(-look.z, -look.y))
        for eye in ("LeftEye", "RightEye"):
            key_rot(rig, eye, eul(x=min(down, 24.0) * k), frame)


READ_HAND = eul(x=0.0)
REACH_EASE = 0.015  # the last share of an arm's length that it gives up slowly


def steady(layer, spec, seated, poser):
    """The layer with its hands turning evenly from where they are to where the gesture has them. Blending where the palm
    and the fingers point, as the shared clips do, flips a hand over in one frame when the two poses are far apart."""
    P = spec.POSE["seat" if seated else "stand"]["arms"]
    most = {}
    for i in range(101):
        for side, g in layer(i / 100).get("arms", {}).items():
            most[side] = max(most.get(side, 0.0), g["k"])
    face = lambda fingers, palm: frame_quat(Vector(fingers).normalized(), Vector(palm).normalized())

    def f(t):
        x = layer(t)
        poser.read = x.get("read")
        if not seated:
            hx = x.get("hips", (0, 0, 0))
            x["hips"] = (hx[0], hx[1], hx[2] + STAND_UP)
        for side, g in x.get("arms", {}).items():
            k = g["k"]
            if k < 1e-5 or not g.get("palm"):
                continue
            palm, fingers = Vector(P[side]["palm"]), Vector(P[side]["fingers"])
            q0 = face(fingers, palm)
            end = lambda a, b: a.lerp(Vector(b), most[side])
            q = q0.slerp(face(end(fingers, g["fingers"]), end(palm, g["palm"])), k / most[side])
            # The shared clip blends by k again: hand it what comes out right.
            g["palm"] = palm + (q @ Vector((0, 0, 1)) - palm) / k
            g["fingers"] = fingers + (q @ Vector((0, 1, 0)) - fingers) / k
        return x

    return f


# ------------------------------------------------------------------ walk
# Each foot over a cycle, 0 at its own heel strike: (when, how far the heel is up), degrees; toes up is negative.
WALK_PITCH = (
    (0.000, -17),
    (0.035, -12),
    (0.085, 0),
    (0.240, 0),
    (0.320, 6),
    (0.410, 20),
    (0.485, 38),
    (0.535, 49),
    (0.580, 53),
    (0.660, 42),
    (0.770, 16),
    (0.870, -5),
    (0.950, -16),
    (1.000, -17),
)
WALK_STANCE, WALK_FRONT = 0.535, 0.386  # share of the cycle on the floor; how far ahead the foot lands, metres
SHOE_BEND = 42.0  # degrees the sole gives at the toes
TOE_CLEAR = 0.016  # how high the swinging shoe passes over the floor


def smooth_curve(keys, x):
    """A periodic curve through keys (x, y) that never overshoots them."""
    X, Y = np.array(keys, float).T
    h, n = np.diff(X), len(X) - 1
    d = np.diff(Y) / h
    m = np.zeros(n + 1)
    for i in range(n + 1):
        a, b, ha, hb = d[i - 1], d[i % n], h[i - 1], h[i % n]
        if a * b > 0:
            m[i] = 3 * (ha + hb) / ((2 * hb + ha) / a + (hb + 2 * ha) / b)
    i = min(int(np.searchsorted(X, x, side="right")) - 1, n - 1)
    t = (x - X[i]) / h[i]
    s = t * t * (3 - 2 * t)
    return Y[i] * (1 - s) + Y[i + 1] * s + h[i] * t * (1 - t) * ((1 - t) * m[i] - t * m[i + 1])


class Stride:
    """One foot's way through a walk on the spot. The planted shoe slides back at exactly the walk's speed, about its heel,
    then the joint of its toes, then its tip; and the ankle is always as high as keeps the shoe's lowest point on the
    floor, or as far over it as the swing asks."""

    def __init__(self, info, side, stride):
        B = info["rig"].data.bones
        A, T = (np.array(B[side + n].head_local) for n in ("Foot", "Toes"))
        co, _ = mesh_arrays(info["shoes"])
        own = (co[:, 0] * A[0] > 0) & (group_array(info["shoes"], [side + "LowerLeg"]) < 0.01)
        ahead = lambda p: np.stack([A[1] - p[..., 1], p[..., 2] - A[2]], -1)  # from the ankle: forward, up
        self.V, self.T = ahead(co[own]), ahead(T)
        self.toe = group_array(info["shoes"], [side + "Toes"])[own][:, None]
        sole = self.V[self.V[:, 1] < -A[2] + 0.012]
        self.heel, self.tip = sole[sole[:, 0].argmin()] * (1, 0), sole[sole[:, 0].argmax()]
        self.heel[1] = -A[2]
        self.stride = stride

    @staticmethod
    def turn(p, deg):
        a = math.radians(deg)
        x, z = p[..., 0], p[..., 1]
        return np.stack([x * math.cos(a) + z * math.sin(a), z * math.cos(a) - x * math.sin(a)], -1)

    def angles(self, ph):
        """The foot's pitch and the bend of the toes back from it."""
        pitch = smooth_curve(WALK_PITCH, ph)
        if pitch <= 0:
            return pitch, 0.0
        h = min(1.0, max(0.0, 0.5 + (SHOE_BEND - pitch) / 12))
        bend = SHOE_BEND * (1 - h) + pitch * h - 6 * h * (1 - h)
        return pitch, max(0.0, bend) * (1 - smoothstep(0.0, 0.5, (ph - WALK_STANCE) / (1 - WALK_STANCE)))

    def lowest(self, pitch, bend):
        """The shoe's lowest point, from the ankle."""
        V = self.V * (1 - self.toe) + (self.T + self.turn(self.V - self.T, -bend)) * self.toe
        return float(self.turn(V, pitch)[:, 1].min())

    def planted(self, ph):
        pitch, bend = self.angles(ph)
        at = WALK_FRONT - self.stride * ph
        if pitch < 0:
            return at + self.heel[0] - self.turn(self.heel, pitch)[0]
        joint = self.tip + self.turn(self.T - self.tip, pitch - bend)
        return at + joint[0] - self.turn(self.T, pitch)[0]

    def at(self, ph):
        """(how far ahead the ankle is, how high, pitch, bend of the toes)."""
        pitch, bend = self.angles(ph)
        if ph <= WALK_STANCE:
            return self.planted(ph), -self.lowest(pitch, bend), pitch, bend
        span, e = 1 - WALK_STANCE, 1e-3
        u = (ph - WALK_STANCE) / span
        y0, y1 = self.planted(WALK_STANCE), self.planted(0.0)
        v0 = (y0 - self.planted(WALK_STANCE - e)) / e * span
        v1 = 0.3 * (self.planted(e) - y1) / e * span
        s = u * u * (3 - 2 * u)
        y = y0 * (1 - s) + y1 * s + u * (1 - u) * ((1 - u) * v0 - u * v1)
        return y, TOE_CLEAR * math.sin(math.pi * u) ** 2 - self.lowest(pitch, bend), pitch, bend


def clip_walk_inv(poser, n=WALK_FRAMES):
    rig, lm = poser.rig, poser.lm
    stride = WALK_SPEED * n / FPS
    feet = {side: Stride(poser.info, side, stride) for side in ("Left", "Right")}
    pelvis_y = -0.020
    worst = 0.0
    for f in range(n + 1):
        t = f / n
        w = 2 * math.pi * t
        hips = (0.014 * math.sin(w - 0.2), pelvis_y - 0.006 * math.cos(2 * w), -0.036 - 0.022 * math.cos(2 * w - 0.35))
        poser._hips_off = Vector(hips)
        turn = -8.0 * math.cos(w)
        list_ = -3.0 * math.sin(w - 0.15)
        q = poser.body(
            f,
            hips=hips,
            hip_rot=(3.0, list_, turn),
            spine=(1.6, -0.7 * list_, -0.45 * turn),
            chest=(1.4 + 0.7 * math.cos(2 * w), -0.25 * list_, -0.65 * turn),
            neck=(-1.5, 0, 0.10 * turn),
            head=(-3.0 - 0.9 * math.cos(2 * w - 0.3), 0.1 * list_, 0.22 * turn),
        )
        for side, s, off in (("Left", 1, 0.0), ("Right", -1, 0.5)):
            bones = rig.data.bones
            P0, H0 = bones[f"{side}UpperLeg"].head_local, bones["Hips"].head_local
            P = H0 + q["Hips"] @ (P0 - H0) + poser._hips_off
            ahead, up, pitch, bend = feet[side].at((t + off) % 1.0)
            A = Vector((s * 0.088, P0.y - ahead, up))
            a, b = blen(rig, f"{side}UpperLeg"), blen(rig, f"{side}LowerLeg")
            worst = max(worst, (A - P).length / (a + b))
            K, A = two_bone(P, A, a, b, (P + A) * 0.5 + Vector((s * 0.06, -1.0, 0.05)))
            q_ul, q_ll = chain_rotations(rig, f"{side}UpperLeg", f"{side}LowerLeg", P, K, A, q["Hips"])
            key_rel(rig, f"{side}UpperLeg", q_ul, q["Hips"], f)
            key_rel(rig, f"{side}LowerLeg", q_ll, q_ul, f)
            key_rel(rig, f"{side}Foot", eul(z=s * 7.0) @ eul(x=pitch), q_ll, f)
            key_rot(rig, f"{side}Toes", eul(x=-bend), f)
        for side, s in (("Left", 1), ("Right", -1)):
            # Each hand goes with the other foot, a little behind it; the forearm folds as it comes forward.
            c = math.cos(w - 0.22) * s
            reach = 0.175 if side == "Left" else 0.135
            fwd = max(0.0, -c)
            W = Vector(
                (
                    s * (0.350 - 0.022 * fwd + (0.052 if side == "Right" else 0.012) * max(0.0, c)),
                    -0.085 + reach * c - 0.030 * fwd,
                    lm["hip_z"] - 0.062 + 0.075 * fwd**1.5 + 0.022 * max(0.0, c) ** 2 + hips[2] * 0.6,
                )
            )
            lag = math.cos(w - 0.55) * s
            fingers = Vector((s * (0.02 - 0.12 * fwd), -0.36 + 0.34 * lag, -1.0))
            poser.arm(
                f,
                side,
                q["UpperChest"],
                W,
                Vector((-s, 0.10 * s * 0 + 0.12, 0.0)),
                fingers,
                "relaxed" if side == "Left" else "pencil",
                Vector((s * 0.52, 0.55, 1.05)),
            )
        key_loc(rig, "Root", (0, 0, 0), f)
    print(f"  walk: {stride:.2f} m a cycle, legs at most {worst:.3f} of their length")


# ------------------------------------------------------------------ the coat's skirt
LEGS = ("LeftUpperLeg", "LeftLowerLeg", "RightUpperLeg", "RightLowerLeg")
LEG_BINS, LEG_ROUND = 14, 20


def leg_shapes(info):
    """The trousers round each leg bone at rest: the radius by how far down the bone and which way round."""
    B = info["rig"].data.bones
    co = np.concatenate([mesh_arrays(info[k])[0] for k in ("trousers", "turnups")])
    # Cloth near the fork goes with both legs and the pelvis: only what a leg truly carries counts as the leg.
    names, W = leg_weights(info, co)
    own = {s: W[:, names.index(s + "UpperLeg")] + W[:, names.index(s + "LowerLeg")] for s in ("Left", "Right")}
    out = []
    for name in LEGS:
        a, b = np.array(B[name].head_local), np.array(B[name].tail_local)
        P = co[own["Left" if name.startswith("Left") else "Right"] > 0.8]
        t, ang, r = leg_coords(P, a, b)
        T = np.zeros((LEG_BINS, LEG_ROUND))
        ok = (t > -0.15) & (t < 1.15)
        i = np.clip((t[ok] * (LEG_BINS - 1)).round().astype(int), 0, LEG_BINS - 1)
        k = (ang[ok] / (2 * math.pi) * LEG_ROUND).astype(int) % LEG_ROUND
        np.maximum.at(T, (i, k), np.minimum(r[ok], 0.125))
        # Every place takes the widest of its neighbours, and gaps in the table are filled from them.
        for _ in range(3):
            near = np.max(
                [
                    np.roll(T, 1, 1),
                    np.roll(T, -1, 1),
                    np.roll(np.pad(T, ((1, 1), (0, 0)), "edge"), 1, 0)[1:-1],
                    np.roll(np.pad(T, ((1, 1), (0, 0)), "edge"), -1, 0)[1:-1],
                ],
                0,
            )
            T = np.where(T > 0, T, near)
        T = np.where(T > 0, T, 0.08)
        out.append((a, b, T))
    return out


def leg_coords(P, a, b):
    """For points P: how far along a..b (0..1), the angle round it (0 in front) and the distance from it."""
    u = b - a
    L = np.linalg.norm(u)
    u = u / L
    e1 = unit(np.array((0.0, -1.0, 0.0)) - u * -u[1])
    e2 = np.cross(u, e1)
    d = P - a
    t = d @ u / L
    q = d - np.clip(t, 0, 1)[:, None] * u * L
    return t, np.arctan2(q @ e2, q @ e1) % (2 * math.pi), np.linalg.norm(q, axis=1)


def leg_gap(P, shapes, T):
    """How far each point is outside the trousers; T turns the points into each leg bone's rest space."""
    out = []
    for (a, b, R), M in zip(shapes, T):
        Q = P @ M[:3, :3].T + M[:3, 3]
        t, ang, r = leg_coords(Q, a, b)
        x = np.clip(t, 0, 1) * (LEG_BINS - 1)
        i = np.minimum(x.astype(int), LEG_BINS - 2)
        f = x - i
        y = ang / (2 * math.pi) * LEG_ROUND - 0.5
        k = np.floor(y).astype(int)
        g = y - k
        at = lambda i, k: R[i, k % LEG_ROUND]
        out.append(
            r - ((at(i, k) * (1 - g) + at(i, k + 1) * g) * (1 - f) + (at(i + 1, k) * (1 - g) + at(i + 1, k + 1) * g) * f)
        )
    return np.min(out, 0)


# Which way each chain swings out, degrees round from the front: before and behind, straight with the stride.
SWING = {"F": 7.0, "S": 88.0, "B": 173.0}


def spread(obj):
    """Where to sample a mesh so nothing slips between its vertices: them, the middles of its edges and of its faces, as
    a function of the vertex positions."""
    E = np.array([e.vertices[:] for e in obj.data.edges])
    F = [np.array([p.vertices[:] for p in obj.data.polygons if len(p.vertices) == k]) for k in (3, 4)]
    return lambda co: np.concatenate([co, co[E].mean(1)] + [co[f].mean(1) for f in F if len(f)])


# The back of the coat under him: which way it turns, how thick its folds stay, and how far over the seat it lies. It
# rolls under him about the middle of hip_fold's ramp; about either end of it, it would crease.
SAT_TURN, SAT_FLAT, SAT_SIDE, SAT_OVER, SAT_FOLD = -97.0, 0.35, 0.90, 0.016, 0.862


def solve_skirt(rig, info, n, loop, seated):
    """Keys the skirt's chains. Each hangs as it was draped, falls inwards a little when the legs close, and is pushed out
    as far as the nearer leg needs; the hem trails the hips by six frames."""
    B = rig.data.bones
    pbs = rig.pose.bones
    scene = bpy.context.scene
    if "skirt_pts" not in info:
        co, _ = mesh_arrays(info["coat_lining"])
        co = np.concatenate([co, spread(info["coat"])(mesh_arrays(info["coat"])[0])])
        az = np.degrees(np.arctan2(co[:, 0], -(co[:, 1] + 0.02)))
        pts = {}
        for k, a in SKIRT.items():
            d = np.abs((az - a + 180) % 360 - 180)
            wide = {"F": 32, "S": 28, "B": 40}[k[0]]
            sel = (
                (d < wide)
                & (co[:, 2] < SKIRT_TOP - 0.05)
                & (np.sign(co[:, 0]) == (1 if k[1] == "L" else -1))
                & (np.abs(co[:, 0]) < 0.33)
            )
            pts[k] = co[sel][::2]
        info["skirt_pts"] = pts
        info["leg_shapes"] = leg_shapes(info)
    shapes = info["leg_shapes"]
    keys = list(SKIRT)
    A1, A2 = np.zeros((n + 1, 6)), np.zeros((n + 1, 6))
    hip_path = np.zeros((n + 1, 3))
    q_seat = {}
    sat = []
    frames = []
    for f in range(n + 1):
        scene.frame_set(f)
        M = pbs["Hips"].matrix @ B["Hips"].matrix_local.inverted()
        hip_path[f] = np.array(M @ B["Hips"].head_local)
        frames.append([np.array(B[x].matrix_local @ pbs[x].matrix.inverted() @ M) for x in LEGS])
        if seated:
            sat.append(M.copy())
            for s in ("Left", "Right"):
                D = {
                    p: (pbs[s + p].matrix @ B[s + p].matrix_local.inverted()).to_quaternion()
                    for p in ("UpperLeg", "LowerLeg")
                }
                qh = M.to_quaternion()
                q_seat[(f, s)] = (qh.inverted() @ D["UpperLeg"], D["UpperLeg"].inverted() @ D["LowerLeg"])
    lean = np.zeros((n + 1, 6))  # how far the side chains go with the stride, in degrees about x

    def settle(a):
        """Never under what is needed at a frame, and smooth between."""
        m = n if loop else n + 1
        x = a[:m]
        idx = np.arange(m)
        at = lambda y, o: y[(idx + o) % m] if loop else y[np.clip(idx + o, 0, m - 1)]
        top = np.max([at(x, o) for o in (-1, 0, 1)], 0)
        ker = np.exp(-0.5 * (np.arange(-4, 5) / 0.9) ** 2)
        x = sum(kk * at(top, o) for kk, o in zip(ker / ker.sum(), range(-4, 5)))
        return np.concatenate([x, x[:1]]) if loop else x

    def solve_chain(c, k):
        P = info["skirt_pts"][k]
        piv, mid = np.array(B[f"Coat{k}1"].head_local), np.array(B[f"Coat{k}2"].head_local)
        need = np.minimum(leg_gap(P, shapes, [np.eye(4)] * 4) - 0.001, 0.008)
        dn, lo = (x[:, None] for x in skirt_share(P))
        upper = (P[:, 2] > SKIRT_MID - 0.02) & (P[:, 2] < 0.835)
        under = P[:, 2] <= SKIRT_MID - 0.02

        def least(f, sel, first, tries):
            """The turn that leaves the least cloth inside the legs, without flinging the skirt out to win the last
            millimetre: a degree costs as much as 0.35 mm, less behind, where the calf kicks up."""
            short = []
            for x in tries:
                a1, a2 = (x, 0.0) if first is None else (first, x)
                R1, R2 = (
                    np.array((eul(x=lean[f, c]) @ Quaternion(axis[k], math.radians(a))).to_matrix())
                    for a in (a1, a1 + a2)
                )
                Q = piv + (P[sel] - piv) @ R1.T
                if first is not None:
                    Q = Q * (1 - lo[sel]) + (piv + R1 @ (mid - piv) + (P[sel] - mid) @ R2.T) * lo[sel]
                Q = P[sel] * (1 - dn[sel]) + Q * dn[sel]
                miss = max(0.0, float((need[sel] - leg_gap(Q, shapes, frames[f])).max()))
                short.append(miss * 1000 + (0.12 if k[0] == "B" else 0.35) * abs(a1 + a2 if first is not None else x))
                if miss == 0.0:
                    break
            return tries[int(np.argmin(short))]

        for f in range(n + 1):
            A1[f, c] = least(f, upper, None, np.arange(-3.0, 46.0, 1.0))
            A2[f, c] = least(
                f,
                under,
                A1[f, c],
                np.arange(max(-A1[f, c] * 0.9, -34.0) if A1[f, c] > 0 else -2.0, 24.0 if k[0] == "B" else 8.0, 1.0),
            )
        both = settle(A1[:, c] + A2[:, c])
        A1[:, c] = settle(A1[:, c])
        A2[:, c] = both - A1[:, c]

    axis = {}  # turning about it swings the hem outwards
    for k in keys:
        a = math.radians(SWING[k[0]] * (1 if k[1] == "L" else -1))
        axis[k] = Vector((-math.cos(a), -math.sin(a), 0))
    if not seated:
        for k in ("FL", "FR", "BL", "BR"):
            solve_chain(keys.index(k), k)
        # Behind, the two halves are one cloth: neither is left far in when the other is pushed out.
        b1, b2 = keys.index("BL"), keys.index("BR")
        tot = A1 + A2
        for A in (A1, tot):
            A[:, b1], A[:, b2] = np.maximum(A[:, b1], 0.6 * A[:, b2]), np.maximum(A[:, b2], 0.6 * A[:, b1])
        A2[:] = tot - A1
        for k in ("SL", "SR"):
            c = keys.index(k)
            lean[:, c] = -0.5 * np.maximum(A1[:, keys.index("F" + k[1])], 0) + 0.75 * np.maximum(
                A1[:, keys.index("B" + k[1])], 0
            )
            solve_chain(c, k)
        info.setdefault("skirt_needs", {})[n] = (A1.copy(), A2.copy())
    m = n if loop else n + 1
    for f in range(n + 1):
        g = (f - 6) % m if loop else max(f - 6, 0)
        lag = hip_path[f % m] - hip_path[g]
        for c, k in enumerate(keys):
            ax = axis[k]
            if seated and k[0] == "B":
                # Sat on: it turns forward where his back meets the seat, and lies flat on it.
                M, head = sat[f], B[f"Coat{k}1"].head_local
                fold = Vector((head.x, head.y, SAT_FOLD))
                at = M @ fold
                at.z = SAT_OVER  # seated clips have the seat at height 0
                R = Quaternion((1, 0, 0), math.radians(SAT_TURN))
                key_rot(rig, f"Coat{k}1", M.to_quaternion().inverted() @ R, f)
                key_loc(rig, f"Coat{k}1", M.inverted() @ (at + R @ (head - fold)) - head, f)
                key_rot(rig, f"Coat{k}2", Quaternion(), f)
            elif seated:
                # Laid along the thigh in front and at the side: each chain moves as if it were the thigh.
                side = "Left" if k[1] == "L" else "Right"
                q1, q2 = q_seat[(f, side)]
                hip, head = B[side + "UpperLeg"].head_local, B[f"Coat{k}1"].head_local
                key_rot(rig, f"Coat{k}1", q1, f)
                key_loc(rig, f"Coat{k}1", hip + q1 @ (head - hip) - head, f)
                key_rot(rig, f"Coat{k}2", Quaternion().slerp(q2, 0.10), f)
            else:
                drag = eul(
                    x=max(-3.0, min(3.0, -math.degrees(lag[1]) * 0.6)), y=max(-3.0, min(3.0, math.degrees(lag[0]) * 0.9))
                )
                key_rot(rig, f"Coat{k}1", eul(x=lean[f, c]) @ Quaternion(ax, math.radians(A1[f, c])), f)
                if f in (0, n):
                    key_loc(rig, f"Coat{k}1", (0, 0, 0), f)
                key_rot(rig, f"Coat{k}2", drag @ Quaternion(ax, math.radians(A2[f, c])), f)
    for c, k in enumerate(keys):
        # Flattened by his weight. The bone's own z runs from front to back.
        pb = pbs[f"Coat{k}1"]
        pb.scale = (1.0, 1.0, {"F": 1.0, "S": SAT_SIDE, "B": SAT_FLAT}[k[0]] if seated else 1.0)
        for f in (0, n):
            pb.keyframe_insert("scale", frame=f, group=pb.name)
    info["skirt_raw"] = {k: float(A1[:, c].max()) for c, k in enumerate(keys)}
    return A1, A2


# ------------------------------------------------------------------ all of them
def straighten(act, n):
    """Runs straight between keys that stand on every frame, as the game will."""
    for layer in act.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for fc in bag.fcurves:
                    if len(fc.keyframe_points) > n:
                        for k in fc.keyframe_points:
                            k.interpolation = "LINEAR"


def bake_inv_clips(rig, info, spec):
    scene = bpy.context.scene
    scene.render.fps = FPS
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)
    poser = InvPoser(rig, info, spec)
    style = getattr(spec, "ACTING", {})
    clips = [("Idle_Stand", 180, False, None), ("Idle_Seated", 180, True, None)]
    clips += [(name, n, seated, inv_layer(name, style)) for name, (n, seated) in ACTING_CLIPS.items()]
    clips += [("Idle_Stand_Watch", 105, False, inv_layer("Idle_Stand_Watch", style)), ("Walk", WALK_FRAMES, False, None)]
    h, m = spec.WATCH
    actions = {}
    for name, n, seated, layer in clips:
        pose_clear(rig)
        act = bpy.data.actions.new(name)
        rig.animation_data.action = act
        poser.read = None
        if name == "Walk":
            clip_walk_inv(poser, n)
        else:
            clip_npc(poser, n, seated, steady(layer or (lambda t: {}), spec, seated, poser))
        loop = layer is None
        a1, a2 = solve_skirt(rig, info, n, loop, seated)
        for f in (0, n):
            turn_own(rig, "WatchHour", -(h % 12 + m / 60) * 30, f)
            turn_own(rig, "WatchMinute", -m * 6, f)
        # In the standing idle he rolls the pencil a quarter turn and back, now and then.
        turns = {0: 0, n: 0}
        if name == "Idle_Stand":
            turns = {0: 0, 58: 0, 72: 90, 112: 90, 128: 0, 180: 0}
            base = FINGER_POSES["pencil"]
            for f in range(56, 132, 2):
                u = (smoothstep(58, 65, f) - smoothstep(65, 72, f)) - (smoothstep(112, 120, f) - smoothstep(120, 128, f))
                (a, b, c), d, e = base["Thumb"]
                p = dict(Thumb=((a, b + 2.0 * u, c), d - 3.0 * u, e + 4.0 * u))
                key_fingers(rig, "Right", p, f, spread=4)
        for f, d in turns.items():
            turn_own(rig, "Pencil", d, f)
        straighten(act, n)
        act.use_fake_user = True
        act["loop"] = loop
        actions[name] = act
        if not seated:
            print(f"  {name}: skirt out {a1.max():.0f} deg above, {(a1 + a2).max():.0f} at the hem")
        rig.animation_data.action = None
    pose_clear(rig)
    return actions


# ------------------------------------------------------------------ checking
def play(rig, act):
    rig.animation_data.action = act
    if act is not None and getattr(act, "slots", None):
        rig.animation_data.action_slot = act.slots[0]


def posed(o, dg):
    """The vertices of o as the pose has them."""
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    return co.reshape(-1, 3).astype(float)


def round_about(n):
    """n directions a camera may look at him from: anywhere but steeply from below."""
    n = int(n / 0.8)
    i = np.arange(n) + 0.5
    z, a = 1 - 2 * i / n, math.pi * (1 + 5**0.5) * i
    r = np.sqrt(1 - z * z)
    return np.stack([r * np.cos(a), r * np.sin(a), z], 1)[z > -0.6]


# A plain chair's seat about its middle, metres: half its width, its front and its back edge.
SEAT_HALF, SEAT_FRONT, SEAT_REAR = 0.21, 0.24, 0.20


def scene_tree(objs, dg, seat=False):
    """One tree of everything in objs as it is posed, with the seat under him if he has one, and the posed points of
    each."""
    verts, tris, at = [], [], []
    if seat:
        verts = [Vector((x * SEAT_HALF, y, 0)) for x in (-1, 1) for y in (-SEAT_FRONT, SEAT_REAR)]
        tris = [(0, 2, 3, 1)]
    for o in objs:
        co = posed(o, dg)
        base = len(verts)
        verts += [Vector(p) for p in co]
        tris += [tuple(v + base for v in p.vertices) for p in o.data.polygons]
        at.append(co)
    return BVHTree.FromPolygons(verts, tris), at


def drop_unseen(rig, info, actions):
    """Takes away what the coat hides of what he wears under it, in every clip. In the fold of his lap nothing is then left to
    come through it."""
    scene = bpy.context.scene
    inner = [info[k] for k in ("trousers", "pullover", "bands", "shirt", "coat_lining")]
    over = [info[k] for k in ("coat", "muffler", "shoes")]
    faces = [[list(p.vertices) for p in o.data.polygons] for o in inner]
    dirs = round_about(56)
    pose_clear(rig)
    play(rig, None)
    scene.frame_set(0)
    dg = bpy.context.evaluated_depsgraph_get()
    coat = scene_tree([info["coat"]], dg)[0]
    under = []  # which faces the coat lies over at rest
    for o, F in zip(inner, faces):
        co = posed(o, dg)
        hid = []
        for f in F:
            c = Vector(co[f].mean(0))
            loc, n, _, _ = coat.find_nearest(c, 0.06)
            hid.append(loc is not None and (c - loc).dot(n) < -0.0005)
        under.append(np.array(hid))
    seen = [np.zeros(len(F), bool) for F in faces]
    for clip, act in actions.items():
        play(rig, act)
        end = int(act.frame_range[1])
        for f in range(0, end + 1, 2 if clip == "Walk" else max(1, end // 6)):
            scene.frame_set(f)
            dg = bpy.context.evaluated_depsgraph_get()
            tree, at = scene_tree(inner + over, dg, "Seated" in clip)
            coat = scene_tree([info["coat"]], dg)[0]
            for k, F in enumerate(faces):
                for i in np.nonzero(~seen[k])[0]:
                    P = at[k][F[i]]
                    n = np.cross(P[1] - P[0], P[2] - P[0])
                    n = n / max(np.linalg.norm(n), 1e-12)
                    c = P.mean(0) + n * 0.0006
                    if not any(tree.ray_cast(Vector(c), Vector(d), 3.0)[0] is None for d in dirs[dirs @ n > 0.05]):
                        continue
                    if under[k][i]:
                        loc, m, _, _ = coat.find_nearest(Vector(c), 0.08)
                        if loc is not None and 0.0004 < (Vector(c) - loc).dot(m):
                            continue  # it shows only because it has come through
                    seen[k][i] = True
    play(rig, None)
    pose_clear(rig)
    for o, F, s in zip(inner, faces, seen):
        for _ in range(2):  # and two rows more, for poses between
            near = {v for f, k in zip(F, s) if k for v in f}
            s = np.array([k or any(v in near for v in f) for f, k in zip(F, s)])
        before = tri_count(o)
        keep_faces(o, lambda f: bool(s[f.index]))
        print(f"  {o.name}: {before - tri_count(o)} of {before} triangles are never seen")


def cloth_check(rig, info, actions, step=5):
    """Looks for cloth coming through cloth, and hands going into the coat: every inner vertex the coat covers at rest must
    stay behind what covered it, or at least out of sight. Returns {clip: {what: (most vertices at once, worst depth in
    mm, (frame, place))}}."""
    layers = ("coat_lining", "trousers", "pullover", "bands", "muffler", "shirt", "cuffs")
    scene = bpy.context.scene
    coat = info["coat"]
    tris = [tuple(p.vertices) for p in coat.data.polygons]
    names = [g.name for g in coat.vertex_groups]
    sleeve = np.zeros(len(coat.data.vertices))
    for v in coat.data.vertices:
        sleeve[v.index] = sum(g.weight for g in v.groups if "Arm" in names[g.group])
    arm_face = np.array([sleeve[list(f)].mean() for f in tris])
    dirs = [Vector(d) for d in round_about(64)]

    def signed(P, bvh):
        s, beside, face = np.full(len(P), 9.0), np.full(len(P), 9.0), np.zeros(len(P), int)
        for i, p in enumerate(P):
            loc, nor, k, _ = bvh.find_nearest(Vector(p), 0.08)
            if loc is None:
                continue
            r = Vector(p) - loc
            s[i] = r.dot(nor)
            beside[i] = (r - nor * s[i]).length
            face[i] = k
        return s, beside, face

    dense = {k: spread(info[k]) if k in ("coat_lining", "trousers", "pullover") else (lambda co: co) for k in layers}
    pose_clear(rig)
    play(rig, None)
    scene.frame_set(0)
    dg = bpy.context.evaluated_depsgraph_get()
    rest = scene_tree([coat], dg)[0]
    covered, cover = {}, {}
    for k in layers:
        s, b, face = signed(dense[k](posed(info[k], dg)), rest)
        covered[k] = (s < -0.0005) & (s > -0.06) & (b < 0.003)
        covered[k] &= arm_face[face] > 0.5 if k == "cuffs" else arm_face[face] < 0.3
        cover[k] = np.array(tris)[face[covered[k]]]
    h = info["hands"]
    hn = [g.name for g in h.vertex_groups]
    palm = np.array([sum(g.weight for g in v.groups if "Arm" not in hn[g.group]) > 0.98 for v in h.data.vertices])
    out = {}
    for clip, act in actions.items():
        play(rig, act)
        res = {}

        def note(what, bad, P, depth):
            i = int(np.argmax(np.where(bad, depth, -1)))
            o = res.get(what, (0, 0.0, None))
            mm = round(float(depth[i]) * 1000, 1)
            res[what] = (max(o[0], int(bad.sum())), max(o[1], mm), (f, P[i].round(2).tolist()) if mm > o[1] else o[2])

        for f in range(0, int(act.frame_range[1]) + 1, 1 if clip == "Walk" else step):
            scene.frame_set(f)
            dg = bpy.context.evaluated_depsgraph_get()
            bvh, (C,) = scene_tree([coat], dg)
            over = [info[k] for k in ("coat_sewn", "coat_rim", "trousers", "pullover", "muffler")]
            all_, _ = scene_tree([coat] + over, dg, "Seated" in clip)
            for k in layers:
                P = dense[k](posed(info[k], dg))[covered[k]]
                s, b, face = signed(P, bvh)
                on_arm = arm_face[face]
                bad = (s > 0.0008) & (s < 0.06) & (b < 0.002) & (on_arm > 0.5 if k == "cuffs" else on_arm < 0.3)
                a0, a1, a2 = (C[cover[k][:, j]] for j in range(3))
                bad &= ((P - (a0 + a1 + a2) / 3) * np.cross(a1 - a0, a2 - a0)).sum(1) > 0
                if "Seated" in clip:  # his legs hang clear of the coat he sits on
                    bad &= P[:, 2] > 0.03
                for i in np.nonzero(bad)[0]:
                    p = Vector(P[i])
                    bad[i] = any(all_.ray_cast(p + d * 0.0008, d, 3.0)[0] is None for d in dirs)
                if bad.any():
                    note(k, bad, P, s)
            P = np.concatenate([posed(h, dg)[palm], posed(info["pencil"], dg)])
            s, b, face = signed(P, bvh)
            bad = (s < -0.001) & (s > -0.06) & (b < 0.002) & (arm_face[face] < 0.3)
            if bad.any():
                note("hand in coat", bad, P, -s)
        out[clip] = res
    play(rig, None)
    pose_clear(rig)
    return out


def motion_check(rig, info, actions):
    """What must hold in every clip. Standing and walking no shoe goes more than 2 mm into the floor, at any frame or half
    frame; no bone turns more than 25 degrees in a frame; he can read the watch he looks at; and seated his coat stays on
    the seat. Prints what it finds and returns the faults."""
    scene, pbs = bpy.context.scene, rig.pose.bones
    faults = []
    for clip, act in actions.items():
        play(rig, act)
        end, seated = int(act.frame_range[1]), "Seated" in clip
        low, most, dial, sunk, last = (9.0, 0), (0.0, "", 0), 0.0, 0.0, {}
        for i in range(end * 2 + 1):
            f = i / 2
            scene.frame_set(int(f), subframe=f % 1)
            dg = bpy.context.evaluated_depsgraph_get()
            if not seated and (clip == "Walk" or i % 6 == 0):
                low = min(low, (float(posed(info["shoes"], dg)[:, 2].min()), f))
            if f % 1:
                continue
            now = {b.name: b.matrix.to_quaternion() for b in pbs}
            for n, q in now.items():
                if n in last and n not in ("WatchHour", "WatchMinute"):
                    a = math.degrees(last[n].rotation_difference(q).angle)
                    most = max(most, (min(a, 360 - a), n, int(f)))
            last = now
            if clip == "Idle_Stand_Watch" and 0.38 <= f / end <= 0.62:
                hub = pbs["WatchHour"]
                eyes = (pbs["LeftEye"].head + pbs["RightEye"].head) * 0.5
                dial = max(dial, math.degrees((hub.tail - hub.head).angle(eyes - hub.head)))
            if seated and i % 20 == 0:
                for k in ("coat", "coat_sewn", "coat_rim", "coat_lining"):
                    P = posed(info[k], dg)
                    P = P[(np.abs(P[:, 0]) < SEAT_HALF) & (P[:, 1] > -SEAT_FRONT) & (P[:, 1] < SEAT_REAR)]
                    sunk = max(sunk, float(-P[:, 2].min()) if len(P) else 0.0)
        said = [f"turns at most {most[0]:.0f} deg a frame ({most[1]}, {most[2]})"]
        if most[0] > 25:
            faults.append(f"{clip}: {most[1]} turns {most[0]:.0f} degrees at frame {most[2]}")
        if not seated:
            said.append(f"shoes at lowest {low[0] * 1000:.1f} mm")
            if low[0] < -0.002:
                faults.append(f"{clip}: a shoe is {-low[0] * 1000:.0f} mm in the floor at frame {low[1]}")
        else:
            said.append(f"coat {sunk * 1000:.0f} mm into the seat")
            if sunk > 0.010:
                faults.append(f"{clip}: the coat is {sunk * 1000:.0f} mm in the seat")
        if dial:
            said.append(f"dial {dial:.0f} deg from his eyes")
            if dial > 25:
                faults.append(f"{clip}: the watch is {dial:.0f} degrees from his eyes")
        print(f"  {clip}: " + ", ".join(said))
    play(rig, None)
    pose_clear(rig)
    return faults
