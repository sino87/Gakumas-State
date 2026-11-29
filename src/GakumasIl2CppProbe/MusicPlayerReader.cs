using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadMusicPlayer(IntPtr presenter, IntPtr musicMaster)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.MusicPlayerScreenModel")
            return null;

        var currentMusic = ReadObjectField(model, "_currentMusic");
        var music = ReadObjectGetter(currentMusic, "get_Value");
        var listType = ReadObjectGetter(ReadObjectField(model, "<CurrentPlayerListType>k__BackingField"), "get_Value");
        int? listKind = ReadObjectTypeName(listType) == "Campus.OutGame.MusicPlayerListType"
            ? Marshal.ReadInt32(il2cpp_object_unbox(listType)) : null;
        if (listKind is < 0 or > 4)
            listKind = null;

        var player = ReadObjectField(presenter, "_player");
        if (ReadObjectTypeName(player) != "Campus.Common.NativeMusicPlayer")
            player = IntPtr.Zero;

        var view = ReadObjectField(presenter, "_view");
        if (ReadObjectTypeName(view) != "Campus.OutGame.MusicPlayerScreenView")
            view = IntPtr.Zero;

        var displayedTitle = ReadVisibleCampusText(ReadObjectField(view, "_currentTitleText"), useTextGetter: true);
        var displayedCredits = ReadVisibleCampusText(ReadObjectField(view, "_currentInfoText"));
        if (music != ReadObjectGetter(currentMusic, "get_Value"))
        {
            displayedTitle = null;
            displayedCredits = null;
        }

        var selectedTrack = ReadMusicPlayerTrack(music, displayedTitle);
        var playback = ReadMusicPlayerPlayback(player, musicMaster, ReadTrackText(music, "id_"), displayedTitle, displayedCredits);
        var isShuffle = ReadScalarField(player, "<IsShuffle>k__BackingField") as bool?;
        int? repeatMode = ReadScalarField(player, "<LoopType>k__BackingField") is int mode &&
            mode is >= 0 and <= 2 ? mode : null;

        return new { selectedTrack, listKind, playback, isShuffle, repeatMode };
    }

    private static object? ReadMusicPlayerTrack(IntPtr music, string? displayedTitle)
    {
        if (ReadObjectTypeName(music) != "Campus.Common.Proto.Client.Master.Music" ||
            ReadTrackText(music, "id_") is not { } musicId)
            return null;

        var metadata = ReadMusicMetadata(music);
        return new
        {
            musicId, masterTitle = metadata.Title, masterDisplayTitle = metadata.DisplayTitle, displayedTitle,
            lyricist = metadata.Lyricist, composer = metadata.Composer, arranger = metadata.Arranger,
        };
    }

    private static string? ReadTrackText(IntPtr music, string field) =>
        ReadScalarField(music, field) is string text && !string.IsNullOrWhiteSpace(text) ? text : null;

    private static object? ReadMusicPlayerPlayback(
        IntPtr player, IntPtr musicMaster, string? selectedMusicId, string? displayedTitle, string? displayedCredits)
    {
        if (player == IntPtr.Zero || ReadScalarGetter(player, "GetState") is not int status ||
            status is < 0 or > 2)
            return null;

        string? musicId = null;
        string? artist = null;
        float? positionSeconds = null;
        float? durationSeconds = null;
        if (status != 0 && ReadScalarGetter(player, "GetCurrentId") is string id &&
            !string.IsNullOrWhiteSpace(id))
        {
            artist = ReadCurrentMusicArtist(player, id);
            positionSeconds = ReadScalarGetter(player, "GetCurrentTime") is float position &&
                float.IsFinite(position) && position >= 0f ? position : null;
            durationSeconds = ReadScalarGetter(player, "GetDuration") is float duration &&
                float.IsFinite(duration) && duration > 0f ? duration : null;
            if (!string.Equals(ReadScalarGetter(player, "GetCurrentId") as string, id, StringComparison.Ordinal))
                return null;
            musicId = id;
        }

        var music = musicId is null ? null : ReadMusicMetadata(musicMaster, musicId);
        var isSelected = musicId is not null && musicId == selectedMusicId;
        return new
        {
            status, musicId, masterTitle = music?.Title, masterDisplayTitle = music?.DisplayTitle,
            displayedTitle = isSelected ? displayedTitle : null, artist,
            lyricist = music?.Lyricist, composer = music?.Composer, arranger = music?.Arranger,
            credits = isSelected ? displayedCredits : null,
            positionSeconds, durationSeconds,
        };
    }

    private static string? ReadCurrentMusicArtist(IntPtr player, string musicId)
    {
        if (ReadScalarField(player, "<CurrentIndex>k__BackingField") is not int index)
            return null;

        var track = ReadReferenceCollectionItem(ReadObjectField(player, "_tracks"), index);
        return ReadObjectTypeName(track) == "Campus.Common.NativeMusicPlayerTrack" &&
            string.Equals(ReadTrackText(track, "<Id>k__BackingField"), musicId, StringComparison.Ordinal)
            ? ReadTrackText(track, "<Artist>k__BackingField") : null;
    }
}
