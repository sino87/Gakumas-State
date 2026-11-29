namespace Doorstop;

public static partial class Entrypoint
{
    private const string RankingSeasonType = "Campus.Common.Proto.Client.Master.ProducerRanking";
    private const string RankingStandingType = "Campus.Common.Proto.Client.Api.ProducerRankingCharacter";
    private const int MaxRankingEntries = 256;

    private sealed record RankingRow(int Rank, long Points, string? PlayerName, bool IsSelf);

    private static (string? Id, string? Name)? ReadProducerRankingSeason(IntPtr season) =>
        ReadObjectTypeName(season) == RankingSeasonType
            ? (ReadScalarField(season, "id_") as string, ReadScalarField(season, "name_") as string) : null;

    private static object? ReadProducerRankingList(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.ProducerRankingCharacterRankingScreenModel")
            return null;

        var character = ReadObjectField(model, "<CurrentCharacter>k__BackingField");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        var season = ReadObjectField(presenter, "_selectedProducerRanking");
        var seasonInfo = ReadProducerRankingSeason(season);
        var content = ReadObjectField(presenter, "_contentPresenter");
        var view = ReadObjectField(content, "_view");
        var list = ReadObjectField(content, "_listPresenter");
        List<RankingRow>? entries = null;
        RankingRow? ownEntry = null;
        if (seasonInfo is not null && ReadObjectTypeName(content) == ScreenIds.ProducerRankingRankingScreenContent &&
            ReadObjectTypeName(list) == "Campus.OutGame.ProducerRankingRankListPresenter" &&
            IsVisibleCanvasGroup(ReadObjectField(view, "_listCanvasGroup")))
        {
            entries = ReadProducerRankingEntries(list, characterId);
            var ownCell = ReadObjectField(view, "_selfRankCellPresenter");
            if (ReadObjectTypeName(ownCell) == "Campus.OutGame.ProducerRankingRankListCellPresenter" &&
                ReadScalarGetter(ownCell, "get_isActiveAndEnabled") is true)
            {
                var ownModel = ReadObjectField(ReadObjectField(ownCell, "_model"), "<ItemModel>k__BackingField");
                var row = ReadProducerRankingRow(ownModel, characterId);
                ownEntry = row is { IsSelf: true } ? row : null;
            }
        }

        if (season != ReadObjectField(presenter, "_selectedProducerRanking") ||
            character != ReadObjectField(model, "<CurrentCharacter>k__BackingField"))
            return null;

        return new
        {
            characterId,
            characterName = ReadScalarGetter(character, "get_Name") as string,
            seasonId = seasonInfo?.Id,
            seasonName = seasonInfo?.Name,
            entries,
            ownEntry,
        };
    }

    private static List<RankingRow>? ReadProducerRankingEntries(IntPtr list, string characterId)
    {
        var items = ReadReferenceCollection(ReadObjectField(list, "_itemModels"), MaxRankingEntries);
        if (items is null)
            return null;

        var entries = new List<RankingRow>(items.Length);
        foreach (var item in items)
        {
            var row = ReadProducerRankingRow(item, characterId);
            if (row is null)
                return null;

            entries.Add(row);
        }

        return entries;
    }

    private static RankingRow? ReadProducerRankingRow(IntPtr model, string characterId)
    {
        if (ReadObjectTypeName(model) != "Campus.OutGame.ProducerRankingRankListItemModel" ||
            !string.Equals(ReadScalarField(model, "<CharacterId>k__BackingField") as string, characterId, StringComparison.Ordinal) ||
            ReadScalarGetter(model, "get_Rank") is not int rank || rank <= 0 ||
            ReadScalarGetter(model, "get_Point") is not long points ||
            ReadScalarField(model, "<IsSelfRank>k__BackingField") is not bool isSelf)
            return null;

        return new(rank, points, ReadRankingPlayerName(ReadObjectGetter(model, "get_Profile")), isSelf);
    }

    private static object? ReadProducerRankingDetailSheet(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.ProducerRankingCharacterDetailSheetModel")
            return null;

        var standing = ReadObjectField(model, "<RankingCharacter>k__BackingField");
        if (ReadObjectTypeName(standing) != RankingStandingType ||
            ReadScalarField(standing, "characterId_") is not string characterId || string.IsNullOrWhiteSpace(characterId) ||
            ReadScalarField(standing, "rank_") is not int rank || rank <= 0 ||
            ReadScalarField(standing, "point_") is not long points)
            return null;

        return new
        {
            characterId,
            rank,
            points,
            playerName = ReadRankingPlayerName(ReadObjectField(model, "<Profile>k__BackingField")),
            bestProduceScore = ReadProducerRankingBestProduceScore(standing, characterId),
        };
    }

    private static string? ReadRankingPlayerName(IntPtr profile) =>
        ReadObjectTypeName(profile) == "Campus.Common.Proto.Client.Common.SimpleProfile"
            ? ReadScalarField(profile, "name_") as string : null;

    private static object? ReadProducerRankingCharacterDetail(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.ProducerRankingCharacterDetailScreenModel")
            return null;

        var character = ReadObjectField(model, "<Character>k__BackingField");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        var season = ReadObjectField(model, "<ProducerRanking>k__BackingField");
        var seasonInfo = ReadProducerRankingSeason(season);
        var standing = ReadObjectField(model, "<ProducerRankingCharacter>k__BackingField");
        var hasStanding = ReadObjectTypeName(standing) == RankingStandingType &&
            string.Equals(ReadScalarField(standing, "characterId_") as string, characterId, StringComparison.Ordinal);

        return new
        {
            characterId,
            characterName = ReadScalarGetter(character, "get_Name") as string,
            seasonId = seasonInfo?.Id,
            seasonName = seasonInfo?.Name,
            rank = hasStanding && ReadScalarField(standing, "rank_") is int rank && rank > 0 ? (int?)rank : null,
            points = hasStanding ? ReadScalarField(standing, "point_") as long? : null,
            bestProduceScore = hasStanding ? ReadProducerRankingBestProduceScore(standing, characterId) : null,
        };
    }

    private static int? ReadProducerRankingBestProduceScore(IntPtr standing, string characterId)
    {
        var bestProduce = ReadObjectField(standing, "produce_");
        return ReadObjectTypeName(bestProduce) == "Campus.Common.Proto.Client.Api.ProducerRankingCharacterProduce" &&
            string.Equals(ReadScalarField(bestProduce, "characterId_") as string, characterId, StringComparison.Ordinal)
            ? ReadScalarField(bestProduce, "highScore_") as int? : null;
    }
}
