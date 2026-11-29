namespace Doorstop;

public static partial class Entrypoint
{
    private static object? ReadStoryProgress(IntPtr presenter)
    {
        var adv = ReadObjectField(presenter, "_advPresenter");
        var engine = ReadObjectField(adv, "<Engine>k__BackingField");
        if (ReadObjectTypeName(engine) != "Campus.ADV.ADVEngine")
            return null;

        var timeline = ReadObjectGetter(engine, "get_Timeline");
        if (ReadObjectTypeName(timeline) != "Campus.ADV.ADVTimelineManager" ||
            ReadScalarField(timeline, "<IsCompleted>k__BackingField") is not false)
            return null;

        var controller = ReadObjectGetter(timeline, "get_Controller");
        if (ReadObjectTypeName(controller) != "Uguiss.Timeline.TimelineController")
            return null;

        double? positionSeconds = ReadScalarGetter(controller, "GetTime") is double time &&
            double.IsFinite(time) && time >= 0 ? time : null;
        double? durationSeconds = ReadScalarGetter(controller, "GetDuration") is double duration &&
            double.IsFinite(duration) && duration > 0 ? duration : null;
        if (durationSeconds is null && positionSeconds is null)
            return null;

        var isPlaying = ReadScalarGetter(controller, "get_IsPlaying") as bool?;
        if (ReadScalarGetter(controller, "get_IsWaiting") is true ||
            ReadScalarGetter(controller, "GetSpeed") is double timelineSpeed && double.IsFinite(timelineSpeed) && timelineSpeed <= 0)
            isPlaying = false;

        var log = ReadObjectGetter(engine, "get_Log");
        int? messageIndex = ReadObjectTypeName(log) == "Campus.ADV.LogManager" &&
            ReadScalarField(log, "<CurrentIndex>k__BackingField") is int index && index >= 0 ? index : null;
        var ui = ReadObjectGetter(engine, "get_UI");
        if (ReadObjectTypeName(ui) != "Campus.ADV.UIManager")
            ui = IntPtr.Zero;

        var isWaiting = ui == IntPtr.Zero ? null : ReadScalarGetter(ui, "get_IsWait") as bool?;
        var isFastForwarding = ReadScalarField(ui, "<IsFastForward>k__BackingField") as bool?;
        double? playbackSpeed = ReadScalarField(ui, "<CurrentSpeed>k__BackingField") is double speed &&
            double.IsFinite(speed) && speed > 0 ? speed : null;

        return new { positionSeconds, durationSeconds, messageIndex, isWaiting, isFastForwarding, playbackSpeed, isPlaying };
    }
}
