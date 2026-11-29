using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const int ProduceLiveOrigin = 1;

    private static (string? MusicId, string? CharacterId, MusicMetadata? Music, string? CharacterName, int? Origin)
        ReadLiveFixedInfo(IntPtr data, MasterGetters masters)
    {
        var musicId = ReadScalarField(data, "<MusicId>k__BackingField") as string;
        var characterId = ReadScalarField(data, "<CharacterId>k__BackingField") as string;
        var music = string.IsNullOrEmpty(musicId) ? null : ReadMusicMetadata(masters.Music, musicId);
        return (musicId, characterId, music, ReadCharacterName(masters.Character, characterId), ReadLiveOrigin(data));
    }

    private static object? ReadLiveReadyScreen(RuntimeFields runtimeFields, object? lastProduceScenario)
    {
        var fields = runtimeFields.Scene;
        if (fields.LoadingManager == IntPtr.Zero)
            return null;

        var manager = il2cpp_field_get_value_object(fields.LoadingManager, IntPtr.Zero);
        if (ReadObjectTypeName(manager) != "Campus.Common.LoadingManager")
            return null;

        var view = ReadObjectField(manager, "_currentLoading");
        if (ReadObjectTypeName(view) != ScreenIds.LiveLoading ||
            !IsVisibleCanvasGroup(ReadObjectField(view, "_rootCanvasGroup")))
            return null;

        var tapPrompt = ReadObjectGetter(ReadObjectField(view, "_tapToStartRoot"), "get_gameObject");
        if (ReadObjectTypeName(tapPrompt) != "UnityEngine.GameObject" ||
            ReadScalarGetter(tapPrompt, "get_activeInHierarchy") is not true)
            return null;

        var parameter = ReadObjectField(view, "_currentParam");
        if (ReadObjectTypeName(parameter) != "Campus.InGame.LiveShowLoadingParam")
            return null;

        var data = ReadObjectField(parameter, "_liveFixedData");
        if (ReadObjectTypeName(data) != "Campus.Live.Data.LiveFixedData")
            return null;

        var title = ReadVisibleCampusText(ReadObjectField(view, "_musicTitle"));
        var musicDescription = ReadVisibleCampusText(ReadObjectField(view, "_musicDescription"));
        var displayedCharacterName = ReadVisibleCampusText(ReadObjectField(view, "_characterName"));
        var (musicId, characterId, music, characterName, origin) = ReadLiveFixedInfo(data, fields.Masters);
        var idolCardId = ReadScalarField(data, "<IdolCardId>k__BackingField") as string;
        var environmentId = ReadScalarField(data, "<EnvironmentId>k__BackingField") as string;
        int? liveType = ReadScalarField(data, "<LiveType>k__BackingField") is int type && type is >= 0 and <= 2 ? type : null;
        var (produceScenario, produceScenarioProbe, produceScenarioError) = ReadProduceLiveScenario(origin, idolCardId, runtimeFields, lastProduceScenario);
        var liveReady = new
        {
            musicId,
            masterTitle = music?.Title,
            masterDisplayTitle = music?.DisplayTitle,
            displayedTitle = title,
            characterId,
            characterName,
            displayedCharacterName,
            musicDescription,
            idolCardId,
            environmentId,
            liveType,
            origin,
            produceScenario,
            produceScenarioProbe,
            produceScenarioError,
        };

        return new { presenter = ScreenIds.LiveLoading, title, path = new[] { ScreenIds.LiveLoading }, liveReady };
    }

    private static object? ReadLive(IntPtr presenter, RuntimeFields runtimeFields, object? lastProduceScenario)
    {
        var masters = runtimeFields.Scene.Masters;
        var model = ReadObjectField(presenter, "_liveModel");
        var execution = ReadObjectField(model, "<ExecutionData>k__BackingField");
        if (ReadScalarField(execution, "<IsLiveStarted>k__BackingField") is not true ||
            ReadScalarField(execution, "<IsLiveEnded>k__BackingField") is not false)
            return null;

        var data = ReadObjectField(model, "<FixedData>k__BackingField");
        var (musicId, characterId, music, characterName, origin) = ReadLiveFixedInfo(data, masters);
        var displayedTitle = ReadLiveDisplayedTitle(presenter);
        var isPaused = ReadScalarField(execution, "<IsPause>k__BackingField") as bool?;
        var positionSeconds = ReadLivePosition(execution);
        var player = ReadObjectField(presenter, "_livePlayer");
        float? durationSeconds = ReadObjectTypeName(player) == "Campus.Live.LivePlayerPresenter" &&
            ReadScalarGetter(player, "get_Duration") is float duration && float.IsFinite(duration) && duration > 0f
            ? duration : null;

        var idolCardId = origin == ProduceLiveOrigin ? ReadScalarField(data, "<IdolCardId>k__BackingField") as string : null;
        var (produceScenario, produceScenarioProbe, produceScenarioError) = ReadProduceLiveScenario(origin, idolCardId, runtimeFields, lastProduceScenario);
        return new
        {
            musicId, masterTitle = music?.Title, masterDisplayTitle = music?.DisplayTitle,
            displayedTitle, characterId, characterName, isPaused, positionSeconds, durationSeconds, origin,
            produceScenario, produceScenarioProbe, produceScenarioError,
        };
    }

    private static string? ReadLiveDisplayedTitle(IntPtr presenter)
    {
        var view = ReadObjectField(presenter, "_view");
        if (ReadObjectTypeName(view) != "Campus.Live.LiveSceneView")
            return null;

        var content = ReadObjectField(view, "_horizontalView");
        if (ReadObjectTypeName(content) is not ("Campus.Live.LiveSceneContentView" or "Campus.Live.LiveScenePanoramaContentView") ||
            ReadReferenceCollection(ReadObjectField(content, "_musicTitles")) is not { } titles)
            return null;

        foreach (var title in titles)
        {
            if (ReadVisibleCampusText(title) is { } displayed)
                return displayed;
        }

        return null;
    }

    private static (object? Scenario, string? Probe, string? Error) ReadProduceLiveScenario(
        int? origin, string? idolCardId, RuntimeFields fields, object? lastProduceScenario)
    {
        if (origin != ProduceLiveOrigin)
            return (null, null, null);
        if (lastProduceScenario is not null)
            return (lastProduceScenario, "carried_from_produce", null);

        try
        {
            var (progress, probe) = ReadUserProduceProgress(fields.Produce);
            if (progress == IntPtr.Zero)
                return (null, probe == "ready" ? "progress_unavailable" : probe, null);
            if (string.IsNullOrEmpty(idolCardId) || ReadScalarField(progress, "idolCardId_") as string != idolCardId)
                return (null, "idol_card_unmatched", null);

            var masters = fields.Scene.Masters;
            var produce = ReadProduceMaster(ReadScalarField(progress, "produceId_") as string, masters);
            var scenario = ReadProduceScenario(progress, produce, masters, out _);
            return (scenario, scenario is null ? "scenario_unavailable" : "read_from_progress", null);
        }
        catch (Exception error)
        {
            return (null, "progress_read_failed", error.GetType().Name);
        }
    }

    private static int? ReadLiveOrigin(IntPtr fixedData) => ReadObjectTypeName(fixedData) == "Campus.Live.Data.LiveFixedData"
        ? ReadScalarField(fixedData, "<LiveFromType>k__BackingField") as int? : null;

    private static float? ReadLivePosition(IntPtr execution)
    {
        var time = ReadObjectGetter(ReadObjectField(execution, "_currentTime"), "get_Value");
        if (ReadObjectTypeName(time) != "System.Single")
            return null;

        var seconds = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(il2cpp_object_unbox(time)));
        return float.IsFinite(seconds) && seconds >= 0f ? seconds : null;
    }
}
