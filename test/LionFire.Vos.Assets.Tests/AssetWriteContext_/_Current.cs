using System.Threading;
using System.Threading.Tasks;
using LionFire.Vos;
using LionFire.Vos.Assets;
using Xunit;

namespace AssetWriteContext_;

public class _Current
{
    /// <summary>A background task keeps the context it was started in, and its own contexts don't disturb those of its starter.</summary>
    [Fact]
    public async Task P_TasksHaveTheirOwnStack()
    {
        using var taskHasContext = new SemaphoreSlim(0);
        using var starterIsDone = new SemaphoreSlim(0);

        var outer = new AssetWriteContext("/outer");
        var task = Task.Run(async () =>
        {
            Assert.Same(outer, AssetWriteContext.Current);
            using (var inner = new AssetWriteContext("/inner"))
            {
                taskHasContext.Release();
                await starterIsDone.WaitAsync();
                Assert.Same(inner, AssetWriteContext.Current);
            }
            Assert.Same(outer, AssetWriteContext.Current);
        });

        await taskHasContext.WaitAsync();
        Assert.Same(outer, AssetWriteContext.Current);
        outer.Dispose();
        Assert.Null(AssetWriteContext.Current);

        starterIsDone.Release();
        await task;
    }
}
