using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Tools;
using Koto.Editor.Ui;
using Koto.Gpu;

namespace Koto.Editor.Tests;

/// <summary>view.render: Claude (or a person) asks the editor for a lit frame of the open scene and gets a PNG with
/// what every pass did; without a GPU the tool says so instead of failing silently.</summary>
[Collection("ImGui")]
public class RenderToolBars
{
    private static GpuDevice? Gpu()
    {
        bool require = Environment.GetEnvironmentVariable("KOTO_REQUIRE_GPU") == "1";
        try
        {
            try
            {
                return GpuDevice.OpenHeadless();
            }
            catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
            {
                return GpuDevice.OpenHeadless(fallbackAdapter: true);
            }
        }
        catch (GpuUnavailableException e) when (!require)
        {
            Assert.Skip(e.Message);
            return null;
        }
    }

    [Fact]
    public void ViewRenderDrawsTheOpenScene()
    {
        using GpuDevice gpu = Gpu()!;
        using var r = new UiRenderer(gpu);
        using var p = new TestProject();
        EditorSession ed = p.Open();
        ed.OpenScene("test-scenes/lit-yard.kscene");
        using var app = new EditorApp(ed, r, null);

        ToolOutput o = ed.Run("view.render", """{"width":640,"height":360,"camera":"scene"}""", "claude");
        var json = (JsonObject)o.Json!;
        Assert.Empty((JsonArray)json["problems"]!);
        Assert.Equal(6, json["draws"]!.GetValue<int>() - 1); // six meshes, the beacon has two parts
        Assert.Equal(50, json["lights"]!.GetValue<int>());
        Assert.Contains("light-cull", ((JsonArray)json["passes"]!).Select(static n => n!.GetValue<string>()));
        (byte[] px, int w, int h) = Png.Decode(o.Png!);
        Assert.Equal((640, 360), (w, h));
        Assert.True(px.Chunk(4).Select(static c => (c[0], c[1], c[2])).Distinct().Count() > 500, "the frame has few colours");

        // a mood override and switches change the plan; the scene view's camera is the default
        var night = (JsonObject)ed.Run("view.render", """{"width":320,"height":180,"mood":"night","bloom":false,"shadows":false}""").Json!;
        Assert.Contains("shadows", ((JsonArray)night["culled"]!).Select(static n => n!.GetValue<string>()));
        Assert.Throws<ToolException>(() => ed.Run("view.render", """{"mood":"sunny"}"""));
        Assert.Throws<ToolException>(() => ed.Run("view.render", """{"camera":"drone"}"""));
        Assert.Empty(GpuDevice.Errors);
    }

    [Fact]
    public void WithoutAGpuItSaysSo()
    {
        using var p = new TestProject();
        EditorSession ed = p.Open();
        ToolException e = Assert.Throws<ToolException>(() => ed.Run("view.render"));
        Assert.Contains("no GPU", e.Message);
    }
}
