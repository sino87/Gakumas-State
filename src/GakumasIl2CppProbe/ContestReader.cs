namespace Doorstop;

public static partial class Entrypoint
{
    private enum ContestPlayType
    {
        Normal = 0,
        History = 2,
    }

    private static object? ReadContestResult(IntPtr managerType, bool isHistory)
    {
        if (managerType == IntPtr.Zero)
            return null;

        var instance = il2cpp_class_get_field_from_name(managerType, "_instance");
        if (instance == IntPtr.Zero || !IsStatic(instance))
            return null;

        var manager = il2cpp_field_get_value_object(instance, IntPtr.Zero);
        if (ReadObjectTypeName(manager) != "Campus.InGame.ContestManager")
            return null;

        var progress = ReadObjectField(manager, "<ProgressData>k__BackingField");
        var playType = isHistory ? ContestPlayType.History : ContestPlayType.Normal;
        if (ReadObjectTypeName(progress) != "Campus.InGame.ContestProgressData" ||
            ReadScalarField(progress, "<PlayType>k__BackingField") is not int actualPlayType || actualPlayType != (int)playType)
            return null;

        return ReadScalarGetter(progress, "get_IsWin") is bool isWin
            ? new { isWin, stages = ReadContestStageResults(progress) }
            : null;
    }

    private static object[]? ReadContestStageResults(IntPtr progress)
    {
        var matches = ReadReferenceCollection(ReadObjectField(progress, "<MatchData>k__BackingField"));
        if (matches is not { Length: > 0 })
            return null;

        var results = new object[matches.Length];
        for (var index = 0; index < matches.Length; index++)
        {
            var match = matches[index];
            if (ReadObjectTypeName(match) != "Campus.InGame.ContestMatchData")
                return null;

            var formation = ReadObjectField(match, "_userFormation");
            if (ReadObjectTypeName(formation) != "Campus.Common.Proto.Client.Api.PvpRateUnitStageFormation" ||
                ReadScalarField(formation, "stage_") is not int stage || stage <= 0 ||
                ReadScalarField(match, "<IsWin>k__BackingField") is not bool isWin ||
                ReadScalarField(match, "<UserTotalScore>k__BackingField") is not int ownTotalScore ||
                ReadScalarField(match, "<RivalTotalScore>k__BackingField") is not int rivalTotalScore ||
                ReadScalarField(match, "<UserBattleScore>k__BackingField") is not int ownBattleScore ||
                ReadScalarField(match, "<RivalBattleScore>k__BackingField") is not int rivalBattleScore)
                return null;

            results[index] = new { stageIndex = stage - 1, isWin, ownTotalScore, rivalTotalScore, ownBattleScore, rivalBattleScore };
        }

        return results;
    }

    private static object? ReadContestSlot(IntPtr presenter, SceneFields fields)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.PvpRateSlotEditScreenModel")
            return null;

        var index = ReadObjectField(model, "<Index>k__BackingField");
        if (ReadObjectTypeName(index) != "Campus.Common.Data.PvpRateIndex" ||
            ReadScalarField(index, "<TeamIndex>k__BackingField") is not int teamIndex || teamIndex < 0 ||
            ReadScalarField(index, "<SlotIndex>k__BackingField") is not int slotIndex || slotIndex < 0)
            return null;

        var slot = ReadObjectGetter(ReadObjectField(model, "<CurrentSlot>k__BackingField"), "get_Value");
        return ReadContestSlotAt(slot, teamIndex, slotIndex, fields);
    }

    private static object? ReadContestLineup(IntPtr presenter, SceneFields fields)
    {
        var model = ReadObjectField(presenter, "_model");
        var unit = ReadObjectTypeName(model) switch
        {
            "Campus.OutGame.PvpRateUnitEditScreenModel" =>
                ReadObjectGetter(ReadObjectField(model, "<CurrentUnit>k__BackingField"), "get_Value"),
            "Campus.OutGame.PvpRateBattleConfirmScreenModel" => ReadObjectField(model, "<OwnUnit>k__BackingField"),
            _ => IntPtr.Zero,
        };
        if (ReadObjectTypeName(unit) is not ("Campus.Common.Data.EditablePvpRateUnit" or "Campus.Common.Data.ReadOnlyPvpRateUnit"))
            return null;

        var teams = ReadReferenceCollection(ReadObjectGetter(unit, "get_Teams"));
        if (teams is null)
            return null;

        var lineup = new List<object>();
        for (var teamIndex = 0; teamIndex < teams.Length; teamIndex++)
        {
            var slots = ReadReferenceCollection(teams[teamIndex]);
            if (slots is null)
                return null;

            for (var slotIndex = 0; slotIndex < slots.Length; slotIndex++)
                lineup.Add(ReadContestSlotAt(slots[slotIndex], teamIndex, slotIndex, fields));
        }

        return lineup;
    }

    private static object ReadContestSlotAt(IntPtr slot, int teamIndex, int slotIndex, SceneFields fields) =>
        new { teamIndex, slotIndex, idolCard = ReadContestSlotIdol(slot, fields) };

    private static object? ReadContestSlotIdol(IntPtr slot, SceneFields fields)
    {
        if (slot == IntPtr.Zero || fields.ContestSlotType == IntPtr.Zero || fields.UserMemoryType == IntPtr.Zero ||
            !il2cpp_class_is_assignable_from(fields.ContestSlotType, il2cpp_object_get_class(slot)))
            return null;

        var cardId = ReadMemoryIdolCardId(ReadObjectField(slot, "<MainMemory>k__BackingField"), fields.UserMemoryType);
        return string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, fields.Masters);
    }

    private static string? ReadMemoryIdolCardId(IntPtr memory, IntPtr userMemoryType) =>
        memory != IntPtr.Zero && userMemoryType != IntPtr.Zero &&
        il2cpp_class_is_assignable_from(userMemoryType, il2cpp_object_get_class(memory))
            ? ReadInterfaceString(memory, userMemoryType, "get_IdolCardId") : null;
}
