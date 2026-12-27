"""The shared clips for a character made with the kits: hands that turn evenly, and what must hold in every clip."""

SEAT_SIDE, SEAT_FRONT, SEAT_REAR, SEAT_THICK = 0.21, 0.21, 0.20, 0.05  # what of a chair lies under everybody who sits on it


class KitPoser(NpcPoser):
    """The cast's poser, with feet that stay where they were put down while the weight goes from one to the other."""
    _down = None

    def legs_standing(self, frame, q_hips, feet_yaw=6.0):
        rig, B = self.rig, self.rig.data.bones
        self._down = self._down or {}
        hips = B["Hips"].head_local
        for side, s in (("Left", 1), ("Right", -1)):
            q = eul(y=s * self.spec.POSE["stand"].get("inset", 0), z=s * feet_yaw)
            hip = B[f"{side}UpperLeg"].head_local
            leg = q @ (B[f"{side}Foot"].head_local - hip)
            at = hips + q_hips @ (hip - hips) + self._hips_off
            down = self._down.setdefault(side, at + leg)
            q_leg = leg.rotation_difference(down - at) @ q
            key_rel(rig, f"{side}UpperLeg", q_leg, q_hips, frame)
            key_rot(rig, f"{side}LowerLeg", Quaternion(), frame)
            key_rel(rig, f"{side}Foot", eul(z=s * feet_yaw), q_leg, frame)
            key_rot(rig, f"{side}Toes", Quaternion(), frame)


def kit_as_posed(o, dg):
    """The vertices of o as the pose has them."""
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    return co.reshape(-1, 3).astype(float)


def kit_clips(rig, info, spec, objs=()):
    """bake_npc_clips with steady hands, and feet on the floor: objs with the shoes among them. A spec may give
    layer(name, style, layer) to put its own gesture in a clip's place, and ACTING may hold a clip's own numbers by its name."""
    P = spec.POSE["stand"]
    shoes = [o for o in objs if o.name.endswith("_Shoes")]
    if shoes and "up" not in P:  # how much higher the hips must be for the soles to stand on the floor
        for t in rig.animation_data.nla_tracks if rig.animation_data else ():
            t.mute = True
        rig.animation_data_create()
        act = rig.animation_data.action = bpy.data.actions.new("Stand")
        for pb in rig.pose.bones:
            pb.rotation_mode = "QUATERNION"
        clip_npc(KitPoser(rig, info, spec), 1, False)
        bpy.context.scene.frame_set(0)
        dg = bpy.context.evaluated_depsgraph_get()
        P["up"] = -min(float(kit_as_posed(o, dg)[:, 2].min()) for o in shoes)
        print(f"  stands {P['up'] * 1000:.1f} mm higher, on the soles")
        rig.animation_data.action = None
        bpy.data.actions.remove(act)
        pose_clear(rig)
    return bake_npc_clips(rig, info, spec, lambda name, style: kit_layer(name, style, spec), KitPoser(rig, info, spec))


def kit_layer(name, style, spec):
    """A character's own version of a shared gesture, with steady hands."""
    style = dict(style, **style.get(name, {}))
    f = acting_layer(name, style)
    if hasattr(spec, "layer"):
        f = spec.layer(name, style, f) or f
    return steady_hands(f, spec, ACTING_CLIPS[name][1])


def kit_gesture_poses(info, spec, moments):
    """Notes where every bone is at some moments of the clips, ((clip, 0 to 1), ...), so that a wrap can be cut to clear the
    arms there. Call it before dressing; kit_cape asks for info["kit_poses"]."""
    rig, scene = info["rig"], bpy.context.scene
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    names = []
    for clip in dict.fromkeys(c for c, _ in moments):
        n, seated = ACTING_CLIPS.get(clip, (180, clip == "Idle_Seated"))
        act = rig.animation_data.action = bpy.data.actions.new("Gesture")
        clip_npc(KitPoser(rig, info, spec), n, seated, kit_layer(clip, spec.ACTING, spec) if clip in ACTING_CLIPS else None)
        for t in (t for c, t in moments if c == clip):
            scene.frame_set(int(round(t * n)))
            bpy.context.view_layer.update()
            names.append(f"{clip} {t}")
            info[names[-1]] = {b.name: np.array(rig.pose.bones[b.name].matrix @ b.matrix_local.inverted()) for b in rig.data.bones}
        rig.animation_data.action = None
        bpy.data.actions.remove(act)
    pose_clear(rig)
    scene.frame_set(0)
    info["kit_poses"] = tuple(names)


def steady_hands(layer, spec, seated):
    """The layer with its hands turning evenly from where they are to where the gesture has them. Blending where the palm
    and the fingers point flips a hand over in one frame when the two poses are far apart."""
    P = spec.POSE["seat" if seated else "stand"]["arms"]
    most = {}
    for i in range(101):
        for side, g in layer(i / 100).get("arms", {}).items():
            most[side] = max(most.get(side, 0.0), g["k"])
    face = lambda fingers, palm: frame_quat(Vector(fingers).normalized(), Vector(palm).normalized())

    def f(t):
        x = layer(t)
        if not seated and "hips" in x:
            x["hips"] = (x["hips"][0], x["hips"][1], 0.0)  # straight legs on a floor
        for side, g in x.get("arms", {}).items():
            k = g["k"]
            if k < 1e-5 or not g.get("palm"):
                continue
            palm, fingers = Vector(P[side].get("palm", (0, 0, -1))), Vector(P[side].get("fingers", (0, -0.2, -1)))
            q0 = face(fingers, palm)
            end = lambda a, b: a.lerp(Vector(b), most[side])
            q = q0.slerp(face(end(fingers, g.get("fingers", fingers)), end(palm, g["palm"])), k / most[side])
            # The clip blends by k again: hand it what comes out right.
            g["palm"] = palm + (q @ Vector((0, 0, 1)) - palm) / k
            g["fingers"] = fingers + (q @ Vector((0, 1, 0)) - fingers) / k
        return x

    return f


def kit_motion(rig, objs, actions, step=6):
    """What must hold in every clip: no bone turns more than 25 degrees in a frame, no shoe goes more than 2.5 mm into the
    floor, and what is worn stays on the seat. Prints what it finds and returns the faults."""
    scene, pbs, faults = bpy.context.scene, rig.pose.bones, []

    muted = [(t, t.mute) for t in rig.animation_data.nla_tracks]
    for t, _ in muted:
        t.mute = True
    for clip, act in actions.items():
        rig.animation_data.action = act
        if getattr(act, "slots", None):
            rig.animation_data.action_slot = act.slots[0]
        seated = "Seated" in clip
        most, low, sunk, last = (0.0, "", 0), (9.0, 0), (0.0, "", 0), {}
        for f in range(int(act.frame_range[1]) + 1):
            scene.frame_set(f)
            now = {b.name: b.matrix.to_quaternion() for b in pbs}
            for n, q in now.items():
                if n in last:
                    a = math.degrees(last[n].rotation_difference(q).angle)
                    most = max(most, (min(a, 360 - a), n, f))
            last = now
            if f % step:
                continue
            dg = bpy.context.evaluated_depsgraph_get()
            for o in objs:
                if not seated and o.name.endswith("_Shoes"):
                    low = min(low, (float(kit_as_posed(o, dg)[:, 2].min()), f))
                elif seated and o.name.split("_")[-1] not in ("Skin", "Eyes", "Lashes", "Hair", "HairCap", "HairLoose", "Hands"):
                    P = kit_as_posed(o, dg)
                    P = P[(np.abs(P[:, 0]) < SEAT_SIDE) & (P[:, 1] > -SEAT_FRONT) & (P[:, 1] < SEAT_REAR) & (P[:, 2] > -SEAT_THICK)]
                    P = P[(np.abs(P[:, 0]) > 0.045) | (P[:, 2] < -0.022)]  # the seam between the legs lies hidden in the cushion
                    if len(P):
                        sunk = max(sunk, (float(-P[:, 2].min()), o.name, f))
        said = f"turns at most {most[0]:.0f} deg a frame ({most[1]}, {most[2]})"
        if most[0] > 25:
            faults.append(f"{clip}: {most[1]} turns {most[0]:.0f} degrees at frame {most[2]}")
        if seated:
            said += f", {sunk[1]} {sunk[0] * 1000:.0f} mm into the seat"
            if sunk[0] > (0.052 if sunk[1].endswith("_Gown") else 0.010):  # a skirt goes down inside an upholstered seat's edge
                faults.append(f"{clip}: {sunk[1]} is {sunk[0] * 1000:.0f} mm in the seat")
        else:
            said += f", shoes at lowest {low[0] * 1000:.1f} mm"
            if low[0] < -0.0025:
                faults.append(f"{clip}: a shoe is {-low[0] * 1000:.0f} mm in the floor at frame {low[1]}")
        print(f"  {clip}: {said}")
    rig.animation_data.action = None
    for t, m in muted:
        t.mute = m
    pose_clear(rig)
    for fault in faults:
        print("  FAULT", fault)
    return faults
