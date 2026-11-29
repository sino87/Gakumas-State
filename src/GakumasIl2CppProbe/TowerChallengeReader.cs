using System.Globalization;

namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadTowerPreparation(IntPtr presenter, SceneFields fields)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.TowerBattleConfirmScreenModel" ||
            ReadScalarField(model, "<TowerId>k__BackingField") is not string towerId || string.IsNullOrWhiteSpace(towerId) ||
            ReadScalarField(model, "<LayerNumber>k__BackingField") is not int floor || floor <= 0)
            return null;

        var character = ReadObjectField(model, "<Character>k__BackingField");
        var hasCharacter = ReadObjectTypeName(character) == "Campus.Common.Proto.Client.Master.Character";
        var slotProperty = ReadObjectField(model, "<CurrentSlot>k__BackingField");
        var slot = ReadObjectGetter(slotProperty, "get_Value");
        var hasSlot = ReadObjectTypeName(slot) == "Campus.Common.Data.ReadOnlySlot";
        var mainMemory = hasSlot ? ReadObjectField(slot, "<MainMemory>k__BackingField") : IntPtr.Zero;
        var cardId = ReadMemoryIdolCardId(mainMemory, fields.UserMemoryType);
        var preparation = hasSlot && !string.IsNullOrWhiteSpace(cardId) ? new
        {
            mainMemoryPower = ReadInterfaceScalar(mainMemory, fields.UserMemoryType, "get_Power") as int?,
            subMemories = ReadTowerSubMemories(slot, fields),
            vocal = ReadScalarField(slot, "<ExamBattleVocal>k__BackingField") as int?,
            dance = ReadScalarField(slot, "<ExamBattleDance>k__BackingField") as int?,
            visual = ReadScalarField(slot, "<ExamBattleVisual>k__BackingField") as int?,
            stamina = ReadScalarField(slot, "<ExamBattleStamina>k__BackingField") as int?,
        } : null;

        var turnText = ReadObjectField(ReadObjectField(presenter, "_view"), "_turn");
        int? totalTurns = ReadVisibleCampusText(turnText, useTextGetter: true) is { } text &&
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var turns) && turns > 0 ? turns : null;

        if (slot != ReadObjectGetter(slotProperty, "get_Value") ||
            mainMemory != (hasSlot ? ReadObjectField(slot, "<MainMemory>k__BackingField") : IntPtr.Zero))
            return null;

        return new
        {
            towerId,
            floor,
            characterId = hasCharacter ? ReadScalarField(character, "id_") as string : null,
            characterName = hasCharacter ? ReadScalarGetter(character, "get_Name") as string : null,
            idolCard = string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, fields.Masters),
            totalTurns,
            preparation,
        };
    }

    private static List<object>? ReadTowerSubMemories(IntPtr slot, SceneFields fields)
    {
        var memories = ReadReferenceCollection(ReadObjectGetter(slot, "get_SubMemories"));
        if (memories is null)
            return null;

        var result = new List<object>(memories.Length);
        for (var index = 0; index < memories.Length; index++)
        {
            var memory = memories[index];
            if (memory == IntPtr.Zero)
                continue;
            var cardId = ReadMemoryIdolCardId(memory, fields.UserMemoryType);
            if (string.IsNullOrWhiteSpace(cardId))
                return null;

            result.Add(new
            {
                slotIndex = index,
                idolCard = ReadIdolCardDetails(cardId, fields.Masters),
                power = ReadInterfaceScalar(memory, fields.UserMemoryType, "get_Power") as int?,
            });
        }

        return result;
    }

    private static object? ReadTowerExam(IntPtr presenter, MasterGetters masters)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.InGame.Exam.ExamScreenModel" ||
            ReadScalarField(model, "<TowerId>k__BackingField") is not string towerId || string.IsNullOrWhiteSpace(towerId) ||
            ReadScalarField(model, "<TowerFloor>k__BackingField") is not int floor || floor <= 0)
            return null;

        var parameter = ReadObjectGetter(presenter, "get_Parameter");
        var hasParameter = ReadObjectTypeName(parameter) == "Campus.InGame.Exam.ExamParameterModel";
        var characterId = hasParameter ? ReadScalarField(parameter, "<CharacterId>k__BackingField") as string : null;
        var cardId = ReadScalarField(model, "<TowerIdolCardId>k__BackingField") as string;
        var totalTurns = hasParameter ? ReadScalarGetter(parameter, "get_LimitTurn") as int? : null;
        var currentTurn = hasParameter ? ReadScalarGetter(parameter, "get_CurrentTurn") as int? : null;
        var remainingTurns = hasParameter ? ReadScalarGetter(parameter, "get_RemainTurn") as int? : null;
        if (hasParameter && currentTurn != ReadScalarGetter(parameter, "get_CurrentTurn") as int?)
            return null;

        return new
        {
            towerId,
            floor,
            characterId,
            characterName = ReadCharacterName(masters.Character, characterId),
            idolCard = string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, masters),
            totalTurns = totalTurns > 0 ? totalTurns : null,
            currentTurn = currentTurn > 0 ? currentTurn : null,
            remainingTurns = remainingTurns >= 0 ? remainingTurns : null,
        };
    }
}
