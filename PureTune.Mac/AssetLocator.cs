using Avalonia.Platform;

namespace PureTune.Mac;

/// <summary>Opens embedded Avalonia resources under Assets/ (avares://PureTune/Assets/...).</summary>
public static class AssetLocator
{
    public static Stream Open(string relativePath)
    {
        var uri = new Uri("avares://PureTune/Assets/" + relativePath.TrimStart('/'));
        return AssetLoader.Open(uri);
    }

    public static bool Exists(string relativePath) => AssetLoader.Exists(new Uri("avares://PureTune/Assets/" + relativePath.TrimStart('/')));
}
