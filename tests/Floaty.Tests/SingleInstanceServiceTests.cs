using Floaty.Services;

namespace Floaty.Tests;

public sealed class SingleInstanceServiceTests
{
    [Fact]
    public async Task ForwardArgumentsDeliversAllPathsToThePipeListener()
    {
        var service = new SingleInstanceService();
        var received = new TaskCompletionSource<IReadOnlyList<string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = service.ListenAsync(paths => received.TrySetResult(paths));

        try
        {
            var expected = new[] { @"C:\files\first image.png", @"D:\docs\manual.pdf" };
            await SingleInstanceService.ForwardArgumentsAsync(expected);
            var actual = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(expected, actual);
        }
        finally
        {
            service.Dispose();
            await listener.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }
}
