namespace Doorstop;

public static partial class Entrypoint
{
    private const int RefreshStepType = 14;

    private static int[]? ReadProduceActionOptions(WindowPath? window)
    {
        if (window is not { Presenter: ScreenIds.ScheduleScreen, Current: var current } ||
            ReadScalarField(current, "_isStepDecided") is not false || ReadScalarField(current, "_isStepDeciding") is not false)
            return null;

        var view = ReadObjectField(current, "_view");
        if (ReadObjectTypeName(view) != "Campus.InGame.Schedule.ScheduleScreenView")
            return null;

        var steps = ReadReferenceCollection(ReadObjectField(view, "_stepDataList"));
        if (steps is null)
            return null;

        var actions = new int[steps.Length];
        for (var index = 0; index < steps.Length; index++)
        {
            var step = steps[index];
            if (ReadObjectTypeName(step) != "Campus.InGame.ProduceStepData" ||
                ReadScalarGetter(step, "get_StepType") is not int action || action <= 0)
                return null;
            actions[index] = action;
        }

        if (!actions.Contains(RefreshStepType) && IsVisibleCanvasGroup(ReadObjectField(view, "_refreshButtonCanvasGroup")))
        {
            Array.Resize(ref actions, actions.Length + 1);
            actions[^1] = RefreshStepType;
        }

        return actions;
    }
}
