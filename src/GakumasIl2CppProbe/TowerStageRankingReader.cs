using System.Globalization;

namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadTowerStageRanking(IntPtr presenter, MasterGetters masters)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.TowerStageRankingTopScreenModel" ||
            ReadScalarField(model, "<SelectedStageNumber>k__BackingField") is not int floor || floor <= 0)
            return null;

        var tower = ReadObjectField(model, "<Tower>k__BackingField");
        if (ReadObjectTypeName(tower) != "Campus.Common.Proto.Client.Master.Tower" ||
            ReadScalarField(tower, "id_") is not string towerId || string.IsNullOrWhiteSpace(towerId) ||
            ReadScalarField(tower, "characterId_") is not string characterId || string.IsNullOrWhiteSpace(characterId))
            return null;

        var view = ReadObjectField(presenter, "_view");
        var seasonIndex = ReadScalarField(model, "<SelectedSeasonIndex>k__BackingField") as int?;
        var onlyOwnedCards = ReadScalarField(model, "<IsOnlyHasCard>k__BackingField") as bool?;
        var orderAscending = ReadScalarField(model, "<IsOrderAsk>k__BackingField") as bool?;
        var characterName = ReadCharacterName(masters.Character, characterId);
        var list = ReadObjectField(presenter, "_idolRankingListPresenter");
        var listGroup = ReadObjectField(view, "_listCanvasGroup");
        var floorText = ReadObjectField(view, "_stageNumberText");
        var floorLabel = ReadTowerRankingFloorLabel(floorText, floor);
        var cards = floorLabel is not null && ReadObjectTypeName(list) == "Campus.OutGame.TowerRankingIdolListPresenter" && IsVisibleCanvasGroup(listGroup) &&
            ReadScalarGetter(listGroup, "get_alpha") is 1f && ReadScalarField(list, "_isDoingSetItemModels") is not true
            ? ReadTowerRankingCards(list, characterId, characterName) : null;

        var seasonPeriod = ReadVisibleCampusText(ReadObjectField(view, "_termLabelText"));
        var isCurrentSeason = ReadScalarGetter(model, "get_IsCurrentSeason") as bool?;
        if (ReadScalarField(model, "<SelectedStageNumber>k__BackingField") is not int currentFloor || floor != currentFloor ||
            seasonIndex != ReadScalarField(model, "<SelectedSeasonIndex>k__BackingField") as int? ||
            onlyOwnedCards != ReadScalarField(model, "<IsOnlyHasCard>k__BackingField") as bool? ||
            orderAscending != ReadScalarField(model, "<IsOrderAsk>k__BackingField") as bool? ||
            floorLabel != ReadTowerRankingFloorLabel(floorText, floor))
            return null;

        return new { towerId, characterId, characterName, floor, floorLabel, seasonPeriod, isCurrentSeason, onlyOwnedCards, cards };
    }

    private static string? ReadTowerRankingFloorLabel(IntPtr text, int floor)
    {
        if (ReadVisibleCampusText(text, useTextGetter: true) is not { } label)
            return null;

        var value = label.AsSpan().TrimEnd();
        var start = value.Length;
        while (start > 0 && value[start - 1] is >= '0' and <= '9')
            start--;

        return int.TryParse(value[start..], NumberStyles.None, CultureInfo.InvariantCulture, out var displayedFloor) && displayedFloor == floor
            ? label : null;
    }

    private static List<object>? ReadTowerRankingCards(IntPtr list, string characterId, string? characterName)
    {
        var items = ReadReferenceCollection(ReadObjectField(list, "_itemModels"));
        if (items is null)
            return null;

        var cards = new List<object>(items.Length);
        foreach (var item in items)
        {
            if (ReadObjectTypeName(item) != "Campus.OutGame.TowerRankingIdolListItemModel")
                return null;

            var card = ReadObjectField(item, "<IdolCard>k__BackingField");
            if (ReadObjectTypeName(card) != "Campus.Common.Proto.Client.Master.IdolCard" ||
                !string.Equals(ReadScalarField(card, "characterId_") as string, characterId, StringComparison.Ordinal) ||
                ReadScalarField(card, "id_") is not string cardId || string.IsNullOrWhiteSpace(cardId))
                return null;

            var idolCard = new { cardId, cardName = ReadScalarField(card, "name_") as string, characterId, characterName };
            var personalRank = ReadScalarField(item, "<Rank>k__BackingField") as int?;
            cards.Add(new
            {
                idolCard,
                isOwned = ReadScalarField(item, "<HasCard>k__BackingField") as bool?,
                isInSeason = ReadScalarField(item, "<IsInSeason>k__BackingField") as bool?,
                personalRank = personalRank > 0 ? personalRank : null,
                personalBestScore = ReadScalarField(item, "<Score>k__BackingField") as long?,
                entries = ReadTowerRankingEntries(ReadObjectField(item, "<Rankings>k__BackingField")),
            });
        }

        return cards;
    }

    private static List<object>? ReadTowerRankingEntries(IntPtr collection)
    {
        var items = ReadReferenceCollection(collection);
        if (items is null)
            return null;

        var entries = new List<object>(items.Length);
        foreach (var item in items)
        {
            if (ReadObjectTypeName(item) != "Campus.OutGame.TowerRankingListItemModel" ||
                ReadScalarGetter(item, "get_Rank") is not int rank ||
                ReadScalarGetter(item, "get_Score") is not long score || score < 0)
                return null;

            var playerName = ReadRankingPlayerName(ReadObjectGetter(item, "get_Profile"));
            if (score == 0 && string.IsNullOrWhiteSpace(playerName))
                continue;
            if (rank <= 0)
                return null;

            entries.Add(new { rank, score, playerName });
        }

        return entries;
    }
}
