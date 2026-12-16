namespace Doorstop;

public static partial class Entrypoint
{
    private static object? ReadTopsProgress(SceneFields fields, WindowPath? window)
    {
        if (window is not { } path)
            return null;
        if (!path.Path.Contains(ScreenIds.RefineWindow))
        {
            if (path.Presenter != ScreenIds.ExamScreen || !path.Path.Contains(ScreenIds.ExamBattleWindow) ||
                path.Exam?.IsReplay is not false)
                return null;
        }

        var manager = fields.UserDataManager == IntPtr.Zero ? IntPtr.Zero
            : il2cpp_field_get_value_object(fields.UserDataManager, IntPtr.Zero);
        var progress = ReadObjectField(manager, "<_userRefineProgress>k__BackingField");
        if (ReadObjectTypeName(progress) != "Campus.Common.Proto.Client.Transaction.UserRefineProgress")
            progress = IntPtr.Zero;
        var characterId = ReadScalarField(progress, "characterId_") as string;
        var scene = ReadObjectField(path.Current, "<Root>k__BackingField");
        var header = ReadObjectField(scene, "_refineHeader");
        var headerView = ReadObjectField(header, "_view");
        return new
        {
            refineId = ReadScalarField(progress, "refineId_") as string,
            title = ReadLocalizedTitle(fields.LocalizedTextLookup, "refine.prepare.top.title"),
            characterId,
            characterName = ReadCharacterName(fields.Masters.Character, characterId),
            sectionNumber = ReadScalarField(progress, "sectionNumber_") as int?,
            sectionLabel = ReadLocalizedTitle(fields.LocalizedTextLookup, "refine.section.name"),
            // The shared header is hidden during exams; its section text still tracks the current phase.
            sectionTypeName = ReadCampusText(ReadObjectField(headerView, "_sectionTypeText")),
        };
    }
}
