using Avalonia.Platform.Storage;
using TimetableGenerator.App;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class GitHubCreditTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenGitHubProfileReturnsLauncherResult(bool success)
    {
        var launcher = new ProfileLauncher(_ => Task.FromResult(success));

        Assert.Equal(success, await MainWindow.OpenGitHubProfileAsync(launcher));
        Assert.Equal(new Uri("https://github.com/Yuvi-Aether"), launcher.RequestedUri);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenGitHubProfileHandlesLauncherExceptions(bool faultedTask)
    {
        var error = new InvalidOperationException("No browser available.");
        var launcher = new ProfileLauncher(_ => faultedTask ? Task.FromException<bool>(error) : throw error);

        Assert.False(await MainWindow.OpenGitHubProfileAsync(launcher));
    }

    private sealed class ProfileLauncher(Func<Uri, Task<bool>> launchUri) : ILauncher
    {
        public Uri? RequestedUri { get; private set; }

        public Task<bool> LaunchUriAsync(Uri uri)
        {
            RequestedUri = uri;
            return launchUri(uri);
        }

        public Task<bool> LaunchFileAsync(IStorageItem file) => throw new NotSupportedException();
    }
}
