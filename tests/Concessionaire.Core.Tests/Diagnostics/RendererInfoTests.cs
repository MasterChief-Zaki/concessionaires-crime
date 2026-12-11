using Concessionaire.Core.Diagnostics;
using Xunit;

namespace Concessionaire.Core.Tests.Diagnostics;

public class RendererInfoTests
{
    [Fact]
    public void Names_method_driver_and_adapter()
    {
        Assert.Equal("forward_plus, vulkan, Test GPU", RendererInfo.Describe("forward_plus", "forward_plus", "vulkan", " Test GPU "));
    }

    [Fact]
    public void Marks_the_compatibility_fallback()
    {
        Assert.True(RendererInfo.IsFallback("forward_plus", "gl_compatibility"));
        Assert.Equal(
            "gl_compatibility, opengl3, llvmpipe (fallback from forward_plus: no SDFGI, fog or SSR)",
            RendererInfo.Describe("forward_plus", "gl_compatibility", "opengl3", "llvmpipe"));
    }

    [Fact]
    public void Compatibility_by_choice_is_not_a_fallback()
    {
        Assert.False(RendererInfo.IsFallback("gl_compatibility", "gl_compatibility"));
        Assert.False(RendererInfo.IsFallback("forward_plus", "forward_plus"));
    }

    [Fact]
    public void Headless_runs_have_no_adapter()
    {
        Assert.Equal("forward_plus, dummy", RendererInfo.Describe("forward_plus", "forward_plus", "dummy", ""));
        Assert.Equal("unknown, unknown", RendererInfo.Describe("", " ", "", " "));
    }
}
