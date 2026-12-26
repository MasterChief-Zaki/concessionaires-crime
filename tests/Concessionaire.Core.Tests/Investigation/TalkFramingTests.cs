using System;
using System.Linq;
using System.Numerics;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class TalkFramingTests
{
    // The investigator's eyes and view, and the conversation card's far edge on a canvas 1920 wide.
    private const float EyeHeight = 1.58f;
    private const float Fov = 72f;
    private const float CardEnd = 764f;

    /// <summary>The canvas sizes the game draws at: 16:9, 16:10, ultrawide, 4:3 and a square window.</summary>
    public static TheoryData<float, float, bool> Views
    {
        get
        {
            var data = new TheoryData<float, float, bool>();
            foreach (var (width, height) in new[] { (1920f, 1080f), (1920f, 1200f), (2560f, 1080f), (1920f, 1440f), (1920f, 1920f) })
            {
                data.Add(width, height, false);
                data.Add(width, height, true);
            }

            return data;
        }
    }

    /// <summary>
    /// Where the eyes of someone <paramref name="distance"/> away are to a camera looking at a point
    /// <paramref name="aimHeight"/> up them and <paramref name="aside"/> to their right as the camera sees them.
    /// </summary>
    private static Vector3 Eyes(float distance, float faceHeight, float aimHeight, float aside = 0f)
    {
        var yaw = MathF.Atan2(-aside, distance);
        var pitch = MathF.Atan2(aimHeight - EyeHeight, MathF.Sqrt((distance * distance) + (aside * aside)));
        var camera = Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(0f, EyeHeight, 0f);
        Assert.True(Matrix4x4.Invert(camera, out var inverse));
        return Vector3.Transform(new Vector3(0f, faceHeight, -distance), inverse);
    }

    private static bool Shows(Vector3 eyes, float width, float height, bool rtl, bool held = false) =>
        TalkFraming.ShowsFace(eyes, Fov, width / height, TalkFraming.BesideCard(CardEnd / width, rtl), held);

    [Fact]
    public void Looking_at_a_tall_mans_middle_from_an_arms_length_loses_his_face()
    {
        // Yassin: eyes 1.68 m up, spoken to from 1.1 m away with the view on the middle of him.
        var eyes = Eyes(1.1f, 1.68f, 0.9f);

        Assert.True(eyes.Y / (-eyes.Z * MathF.Tan(Fov * MathF.PI / 360f)) > 1f, "his eyes should be above the top of the view");
        Assert.False(Shows(eyes, 1920f, 1080f, rtl: false));
        Assert.True(Shows(Eyes(1.1f, 1.68f, 1.4f), 1920f, 1080f, rtl: false));
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void A_view_that_passes_has_the_eyes_well_on_screen_and_beside_the_card(float width, float height, bool rtl)
    {
        var passed = 0;
        foreach (var distance in Steps(0.55f, 2.1f, 0.1f))
        {
            foreach (var face in Steps(1.0f, 1.9f, 0.05f))
            {
                foreach (var aim in Steps(0f, 2f, 0.1f))
                {
                    foreach (var aside in Steps(-0.35f, 0.35f, 0.07f))
                    {
                        var eyes = Eyes(distance, face, aim, aside);
                        if (!Shows(eyes, width, height, rtl, held: true))
                        {
                            continue;
                        }

                        passed++;
                        var half = -eyes.Z * MathF.Tan(Fov * MathF.PI / 360f);
                        var x = ((eyes.X / (half * width / height)) + 1f) * width / 2f;
                        var y = (1f - (eyes.Y / half)) * height / 2f;
                        Assert.InRange(y, 0f, height);

                        // Both eyes too, not only the middle between them.
                        var eye = 0.035f / half * height / 2f;
                        Assert.InRange(x - eye, rtl ? 0f : CardEnd, width);
                        Assert.InRange(x + eye, 0f, rtl ? width - CardEnd : width);
                    }
                }
            }
        }

        Assert.True(passed > 1000, $"only {passed} views passed");
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void Looking_anyone_in_the_face_always_passes(float width, float height, bool rtl)
    {
        foreach (var distance in Steps(0.55f, 2.1f, 0.05f))
        {
            foreach (var face in Steps(1.0f, 1.9f, 0.05f))
            {
                Assert.True(Shows(Eyes(distance, face, face), width, height, rtl), $"a face {face:0.00} m up, from {distance:0.00} m");
            }
        }
    }

    [Fact]
    public void Someone_behind_or_against_the_camera_does_not_pass()
    {
        Assert.False(Shows(new Vector3(0f, 0f, 1f), 1920f, 1080f, rtl: false));
        Assert.False(Shows(new Vector3(0f, 0f, -0.05f), 1920f, 1080f, rtl: false));
    }

    [Fact]
    public void A_view_already_showing_the_face_forgives_a_little_sway()
    {
        // The highest face that still fits, and one a sway above it.
        var half = MathF.Tan(Fov * MathF.PI / 360f);
        var edge = new Vector3(0f, half - TalkFraming.Forehead - 0.001f, -1f - TalkFraming.FaceDepth);
        var swayed = edge + new Vector3(0f, 0.02f, 0f);

        Assert.True(Shows(edge, 1920f, 1080f, rtl: false));
        Assert.False(Shows(swayed, 1920f, 1080f, rtl: false));
        Assert.True(Shows(swayed, 1920f, 1080f, rtl: false, held: true));
    }

    [Fact]
    public void The_card_leaves_the_far_side_clear_mirrored_for_a_right_to_left_language()
    {
        Assert.Equal(new ScreenRect(-0.5f, 1f, -1f, 1f), TalkFraming.BesideCard(0.25f, rightToLeft: false));
        Assert.Equal(new ScreenRect(-1f, 0.5f, -1f, 1f), TalkFraming.BesideCard(0.25f, rightToLeft: true));
    }

    private static float[] Steps(float from, float to, float step) =>
        [.. Enumerable.Range(0, (int)MathF.Round((to - from) / step) + 1).Select(i => from + (i * step))];
}
