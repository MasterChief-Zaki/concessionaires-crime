using System;
using System.Numerics;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// Whether a view shows the face of someone the player might talk to. The view stays the player's through a
/// conversation, held where it pointed when Talk was pressed, so Talk is only offered from a view this passes: the whole
/// face on the screen, clear of the conversation card.
/// </summary>
public static class TalkFraming
{
    /// <summary>From the eyes up to the top of the forehead, and down to under the chin, in metres.</summary>
    public const float Forehead = 0.12f;
    public const float Chin = 0.15f;

    /// <summary>From the middle of the face to past a cheek, in metres.</summary>
    public const float Cheek = 0.09f;

    /// <summary>How much nearer the camera the face is than the middle of the head, in metres.</summary>
    public const float FaceDepth = 0.08f;

    /// <summary>
    /// How much of each of those a view that already shows the face may lose, in metres: people sway as they stand, and
    /// the offer to talk must not come and go with it.
    /// </summary>
    public const float Sway = 0.03f;

    /// <summary>The part of the screen a card at the reading start leaves clear, as far down and up as the screen goes.</summary>
    /// <param name="cardEnd">How far across the view the card reaches from its side, as a share of the width.</param>
    /// <param name="rightToLeft">The card stands on the right.</param>
    public static ScreenRect BesideCard(float cardEnd, bool rightToLeft)
    {
        var edge = (2f * cardEnd) - 1f;
        return rightToLeft ? new ScreenRect(-1f, -edge, -1f, 1f) : new ScreenRect(edge, 1f, -1f, 1f);
    }

    /// <summary>Whether the face shows inside <paramref name="clear"/>.</summary>
    /// <param name="eyes">Between the eyes, from the camera: x to its right, y up, z behind it.</param>
    /// <param name="verticalFov">The camera's vertical field of view, in degrees.</param>
    /// <param name="aspect">The view's width over its height.</param>
    /// <param name="clear">The part of the screen the face must be in.</param>
    /// <param name="held">The view already showed the face a moment ago, so <see cref="Sway"/> is forgiven.</param>
    public static bool ShowsFace(Vector3 eyes, float verticalFov, float aspect, ScreenRect clear, bool held = false)
    {
        var depth = -eyes.Z - FaceDepth;
        if (depth <= 0.01f)
        {
            return false;
        }

        var forgiven = held ? Sway : 0f;
        var halfHeight = depth * MathF.Tan(verticalFov * MathF.PI / 360f);
        var halfWidth = halfHeight * aspect;

        // Close to someone in a narrow window the card leaves less than a face's width beside the middle of the view. No
        // more is asked than looking straight at them gives, or they could not be spoken to from there at all.
        var side = MathF.Min((Cheek - forgiven) / halfWidth, 0.9f * MathF.Min(clear.MaxX, -clear.MinX));
        return (eyes.Y + Forehead - forgiven) / halfHeight <= clear.MaxY
            && (eyes.Y - Chin + forgiven) / halfHeight >= clear.MinY
            && (eyes.X / halfWidth) + side <= clear.MaxX
            && (eyes.X / halfWidth) - side >= clear.MinX;
    }
}
