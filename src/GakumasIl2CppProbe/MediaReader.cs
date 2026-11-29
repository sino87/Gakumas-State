namespace Doorstop;

public static partial class Entrypoint
{
    private const string MediaMovieParameterType = "Campus.OutGame.MediaMoviePlayTransitionParam";
    private const string MediaMasterType = "Campus.Common.Proto.Client.Master.Media";

    private enum MediaMovieStatus
    {
        Preparing = 1,
        Ready,
        Playing,
        Paused,
        Ended,
        Stopped,
    }

    private static object ReadMediaMoviePlayback(IntPtr presenter, ReadOnlySpan<NavigationNode> navigation)
    {
        var parameter = ReadObjectField(presenter, "_param");
        var assetId = ReadObjectTypeName(parameter) == MediaMovieParameterType
            ? ReadScalarField(parameter, "<AssetId>k__BackingField") as string : null;
        var media = string.IsNullOrWhiteSpace(assetId) ? IntPtr.Zero : FindMediaMovie(navigation, assetId);
        var playerView = ReadObjectField(presenter, "_player");
        var player = ReadObjectTypeName(playerView) == "Campus.OutGame.CommonVideoPlayerView"
            ? ReadObjectField(playerView, "_player") : IntPtr.Zero;
        var status = ReadObjectTypeName(player) == "Campus.Common.CampusVideoPlayer" ? ReadMediaMovieStatus(player) : null;
        var hasTimeline = status is MediaMovieStatus.Ready or MediaMovieStatus.Playing or MediaMovieStatus.Paused or MediaMovieStatus.Ended;
        var positionSeconds = hasTimeline ? ReadMediaMovieTime(player, "GetTime") : null;
        var durationSeconds = hasTimeline ? ReadMediaMovieTime(player, "GetDuration") : null;
        return new
        {
            assetId,
            id = ReadScalarField(media, "id_") as string,
            title = ReadScalarField(media, "name_") as string,
            status,
            positionSeconds = positionSeconds >= 0 ? positionSeconds : null,
            durationSeconds = durationSeconds > 0 ? durationSeconds : null,
        };
    }

    private static IntPtr FindMediaMovie(ReadOnlySpan<NavigationNode> navigation, string assetId)
    {
        var assetKey = assetId.EndsWith(".usm", StringComparison.OrdinalIgnoreCase) ? assetId[..^4] : assetId;
        for (var index = navigation.Length - 1; index >= 0; index--)
        {
            var source = navigation[index];
            if (source.Presenter is not (ScreenIds.MediaMovieScreen or ScreenIds.MediaTopScreen))
                continue;

            var list = ReadObjectField(source.Instance, "_movieList");
            return FindMediaByAsset(ReadObjectField(list, "_itemModels"), assetKey);
        }

        return IntPtr.Zero;
    }

    private static IntPtr FindMediaByAsset(IntPtr collection, string assetId)
    {
        if (ReadReferenceCollection(collection, maxSize: 256) is not { } items)
            return IntPtr.Zero;

        foreach (var item in items)
        {
            var entry = ReadMediaEntry(item);
            if (string.Equals(ReadScalarField(entry, "assetId_") as string, assetId, StringComparison.Ordinal))
                return entry;
        }

        return IntPtr.Zero;
    }

    private static MediaMovieStatus? ReadMediaMovieStatus(IntPtr player)
    {
        if (ReadScalarGetter(player, "IsPaused") is true)
            return MediaMovieStatus.Paused;
        if (ReadScalarGetter(player, "IsEnd") is true)
            return MediaMovieStatus.Ended;
        if (ReadScalarGetter(player, "IsPlaying") is true)
            return MediaMovieStatus.Playing;
        if (ReadScalarGetter(player, "IsPreparing") is true)
            return MediaMovieStatus.Preparing;
        if (ReadScalarGetter(player, "IsReady") is true)
            return MediaMovieStatus.Ready;
        return ReadScalarGetter(player, "IsStop") is true ? MediaMovieStatus.Stopped : null;
    }

    private static double? ReadMediaMovieTime(IntPtr player, string getter) =>
        ReadScalarGetter(player, getter) is double value && double.IsFinite(value) ? value : null;

    private static object? ReadMediaTop(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.MediaTopScreenModel")
            return null;

        var view = ReadObjectField(presenter, "_view");
        return new
        {
            movie = ReadMediaCategory(ReadObjectField(presenter, "_movieList"), view, "get_MovieButton"),
            comic = ReadMediaCategory(ReadObjectField(presenter, "_comicList"), view, "get_ComicButton"),
            fourPanelComic = ReadMediaCategory(ReadObjectField(presenter, "_fourPanelComicList"), view, "get_FourPanelComicButton"),
            externalLinks = ReadMediaExternalLinks(model),
        };
    }

    private static object ReadMediaCategory(IntPtr list, IntPtr view, string buttonGetter)
    {
        var canOpenList = ReadMediaListButton(ReadObjectGetter(view, buttonGetter));
        var previews = ReadMediaPreviews(ReadObjectField(list, "_itemModels"));
        return new { canOpenList, previews };
    }

    private static bool? ReadMediaListButton(IntPtr button)
    {
        if (button == IntPtr.Zero)
            return null;

        var gameObject = ReadObjectGetter(button, "get_gameObject");
        if (gameObject == IntPtr.Zero || ReadScalarGetter(gameObject, "get_activeInHierarchy") is not bool active)
            return null;

        if (!active)
            return false;
        var enabled = ReadScalarGetter(button, "get_enabled") as bool?;
        return enabled is true
            ? ReadScalarGetter(button, "get_IsEnabled") as bool?
            : enabled;
    }

    private static object[]? ReadMediaPreviews(IntPtr collection) =>
        ReadReferenceCollection(collection)?.Select(ReadMediaPreview).OfType<object>().ToArray();

    private static object? ReadMediaPreview(IntPtr item)
    {
        var media = ReadMediaEntry(item);
        if (ReadScalarField(media, "id_") is not string id || string.IsNullOrEmpty(id))
            return null;

        var name = ReadScalarField(media, "name_") as string;
        var externalUrl = ReadScalarField(media, "externalUrl_") as string;
        return new { id, name, externalUrl = string.IsNullOrEmpty(externalUrl) ? null : externalUrl };
    }

    private static IntPtr ReadMediaEntry(IntPtr item)
    {
        var media = ReadObjectTypeName(item) switch
        {
            "Campus.OutGame.MediaContentHeadingListItemModel" or
                "Campus.OutGame.MediaMovieGridListMovieItemModel" => ReadObjectField(item, "<Content>k__BackingField"),
            _ => IntPtr.Zero,
        };
        return ReadObjectTypeName(media) == MediaMasterType ? media : IntPtr.Zero;
    }

    private static object[]? ReadMediaExternalLinks(IntPtr model) =>
        ReadReferenceCollection(ReadObjectField(model, "<OtherContents>k__BackingField"))
            ?.Select(ReadMediaExternalLink).OfType<object>().ToArray();

    private static object? ReadMediaExternalLink(IntPtr item)
    {
        if (ReadObjectTypeName(item) != "Campus.OutGame.MediaOtherListItemModel" ||
            ReadScalarField(item, "<Id>k__BackingField") is not string id || string.IsNullOrEmpty(id))
            return null;

        var url = ReadScalarField(item, "<Url>k__BackingField") as string;
        return string.IsNullOrEmpty(url) ? null : new { id, url };
    }
}
