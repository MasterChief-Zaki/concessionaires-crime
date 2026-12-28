using System.Collections.Generic;
using System.Threading.Tasks;
using Concessionaire.Game.Core;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL, not gameplay (debug builds only): checks that whoever the player is talking to can be seen. The view
/// stays the player's for the whole conversation, held where it pointed when Talk was pressed, so Talk must only be
/// offered from a view that shows the face, clear of the conversation card.
/// <para>
/// <see cref="Sweep"/> stands the investigator all round a person, near and far, wherever there is room, and looks over
/// them from the feet up and from side to side: no view that offers Talk may lose the face, and looking them in the
/// face must always offer it. It only looks; nothing is pressed, and it takes a few frames.
/// </para>
/// </summary>
public sealed class TalkCheck(Node host, InvestigationScene scene)
{
    /// <summary>From the brow to the eyes, from the eyes to the chin, and from the middle of the face to its side, in metres.</summary>
    private const float Brow = 0.08f;
    private const float Chin = 0.11f;
    private const float Side = 0.055f;

    private const int Directions = 16;

    /// <summary>The window shapes checked: 16:9, 16:10, ultrawide, a small 16:9 window and a small 4:3 one.</summary>
    public static readonly IReadOnlyList<Vector2I> Windows = [new(1920, 1080), new(1920, 1200), new(2560, 1080), new(1280, 720), new(1024, 768)];

    private static readonly float[] Distances = [0.6f, 0.8f, 1.0f, 1.2f, 1.5f, 1.8f, 2.1f];
    private static readonly float[] Sides = [-0.28f, -0.14f, 0f, 0.14f, 0.28f];

    private static bool Headless => DisplayServer.GetName() == "headless";

    /// <summary>What a <see cref="Sweep"/> found: the first few faults in words, and how much was looked at.</summary>
    public sealed record Findings(int Spots, int Views, int Offered, int Lost, IReadOnlyList<string> Faults);

    /// <summary>
    /// Gives the game a window of <paramref name="window"/>. A headless run has no window, so its canvas is given the
    /// size the project's stretch settings would make of one that shape.
    /// </summary>
    public async Task Resize(Vector2I window)
    {
        if (Headless)
        {
            var root = host.GetTree().Root;
            var design = new Vector2(ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt32(), ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt32());
            var scale = Mathf.Min(window.X / design.X, window.Y / design.Y);
            root.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            root.ContentScaleSize = new Vector2I(Mathf.RoundToInt(window.X / scale), Mathf.RoundToInt(window.Y / scale));
        }
        else
        {
            DisplayServer.WindowSetSize(window);
        }

        for (var frame = 0; frame < 6; frame++)
        {
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>Looks over one person from all round, and puts the investigator back where they stood.</summary>
    public async Task<Findings> Sweep(string npcId)
    {
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.PhysicsFrame);
        var npc = scene.Npcs[npcId];
        var player = scene.Player;
        var (home, yaw, pitch) = (player.GlobalPosition, player.Yaw, player.Pitch);
        var faults = new List<string>();
        var (spots, views, offered, lost) = (0, 0, 0, 0);
        var face = npc.FacePoint;
        foreach (var (feet, distance) in Spots(npc, Distances))
        {
            spots++;
            player.PlaceAt(feet, 0);
            var eye = player.Camera.GlobalPosition;
            var across = (face - eye with { Y = face.Y }).Normalized().Cross(Vector3.Up);
            for (var height = 0.1f; height < 1.85f; height += 0.1f)
            {
                foreach (var side in Sides)
                {
                    views++;
                    Aim(player, feet, new Vector3(face.X, npc.GlobalPosition.Y + height, face.Z) + (across * side));
                    if (!ReferenceEquals(player.Reached(), npc))
                    {
                        continue;
                    }

                    offered++;
                    if (Fault(npc) is { } fault)
                    {
                        lost++;
                        if (lost == 1)
                        {
                            faults.Add($"{npcId}: Talk is offered {distance:0.0} m away looking {height:0.0} m up them, but {fault}");
                        }
                    }
                }
            }

            Aim(player, feet, face);
            if (eye.DistanceTo(face) < Interactable.Reach - 0.1f && !ReferenceEquals(player.Reached(), npc))
            {
                faults.Add($"{npcId}: looking them in the face from {distance:0.0} m away, at {feet}, does not offer Talk");
            }
        }

        player.PlaceAt(home, yaw, pitch);
        if (spots == 0 || offered == 0)
        {
            faults.Add($"{npcId}: nobody could talk to them ({spots} places to stand, {offered} views that offer Talk)");
        }

        return new Findings(spots, views, offered, lost, faults);
    }

    /// <summary>What is wrong with how the view shows <paramref name="npc"/>'s face beside the conversation card, or null.</summary>
    public string? Fault(CaseNpc npc)
    {
        var camera = scene.Player.Camera;
        var size = host.GetViewport().GetVisibleRect().Size;
        var face = npc.FacePoint;
        if (camera.IsPositionBehind(face))
        {
            return "the face is behind the view";
        }

        var brow = camera.UnprojectPosition(face + (Vector3.Up * Brow));
        var chin = camera.UnprojectPosition(face + (Vector3.Down * Chin));
        if (brow.Y < 0 || chin.Y > size.Y)
        {
            return $"the face runs from {brow.Y:0} to {chin.Y:0} down a view {size.Y:0} high";
        }

        // The card stands at the reading start; it is laid out whether or not it is up, but mirrors only once opened.
        var card = scene.ConversationPanel.CardRect;
        var start = Mathf.Min(card.Position.X, size.X - card.End.X);
        var right = camera.GlobalBasis.X * Side;
        var (a, b) = (camera.UnprojectPosition(face - right).X, camera.UnprojectPosition(face + right).X);
        var (from, to) = SettingsService.Instance.CurrentLocale.IsRightToLeft ? (0f, size.X - start - card.Size.X) : (start + card.Size.X, size.X);
        return a < from || b > to ? $"the face is {a:0} to {b:0} across, and the card leaves {from:0} to {to:0} clear" : null;
    }

    /// <summary>
    /// The places round <paramref name="npc"/>, at each of <paramref name="distances"/>, with a floor, room for the investigator and
    /// nothing between their eyes and the face. Must be called from the physics step.
    /// </summary>
    public IEnumerable<(Vector3 Feet, float Distance)> Spots(CaseNpc npc, IEnumerable<float> distances)
    {
        var player = scene.Player;
        var space = player.GetWorld3D().DirectSpaceState;
        var face = npc.FacePoint;
        var body = new CapsuleShape3D { Radius = 0.27f, Height = 1.66f };
        foreach (var distance in distances)
        {
            for (var i = 0; i < Directions; i++)
            {
                var angle = Mathf.Tau * i / Directions;
                var over = face + (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance);
                var floor = space.IntersectRay(PhysicsRayQueryParameters3D.Create(over, over + (Vector3.Down * 2.2f), Interactable.WorldLayer, [player.GetRid()]));
                if (floor.Count == 0)
                {
                    continue;
                }

                var feet = floor["position"].AsVector3() + (Vector3.Up * 0.01f);
                if (Mathf.Min(Mathf.Abs(feet.Y), Mathf.Abs(feet.Y - 5.4f)) > 0.16f)
                {
                    // On the furniture, not on one of the villa's two floors.
                    continue;
                }

                var room = new PhysicsShapeQueryParameters3D
                {
                    Shape = body,
                    Transform = new Transform3D(Basis.Identity, feet + (Vector3.Up * 0.88f)),
                    CollisionMask = Interactable.WorldLayer,
                    Exclude = [player.GetRid()],
                };
                if (space.IntersectShape(room, 1).Count > 0)
                {
                    continue;
                }

                var sight = space.IntersectRay(PhysicsRayQueryParameters3D.Create(feet + (Vector3.Up * 1.58f), face, Interactable.WorldLayer, [player.GetRid(), .. npc.OwnBodies()]));
                if (sight.Count == 0)
                {
                    yield return (feet, distance);
                }
            }
        }
    }

    /// <summary>Stands the investigator at <paramref name="feet"/>, looking at <paramref name="point"/>.</summary>
    public static void Aim(InvestigatorController player, Vector3 feet, Vector3 point)
    {
        player.PlaceAt(feet, 0);
        var forward = (point - player.Camera.GlobalPosition).Normalized();
        player.PlaceAt(feet, Mathf.Atan2(-forward.X, -forward.Z), Mathf.Asin(Mathf.Clamp(forward.Y, -1f, 1f)));
    }
}
