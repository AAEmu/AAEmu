using AAEmu.Game.IO;
using AAEmu.Game.Physics.Navigation;

namespace AAEmu.UnitTests.Game.Physics.Navigation;

public class NavigationClientDataTests
{
    [Test]
    [Explicit]
    public async Task LoadCell_RealStarterArea_ReturnsCollisionTriangles()
    {
        var pak = Environment.GetEnvironmentVariable("AAEMU_NAV_TEST_PAK") ?? throw new InvalidOperationException("Set AAEMU_NAV_TEST_PAK to your 1.2 game_pak.");
        await Assert.That(ClientFileManager.AddSource(pak)).IsTrue();
        try
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            var scene = ClientNavigationWorld.LoadCell("main_world", 12, 15);
            Console.WriteLine($"Starter collision loaded {scene.TriangleCount} triangles in {started.Elapsed}.");
            await Assert.That(scene.TriangleCount > 1000).IsTrue();
        }
        finally
        {
            ClientFileManager.ClearSources();
        }
    }
}
