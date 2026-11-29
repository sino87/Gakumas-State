namespace Doorstop;

public static partial class Entrypoint
{
    private const string NpcMobMasterName = "ProduceExamBattleNpcMob";

    private enum TowerResultPhase
    {
        Score = 1,
        ClearRank = 2,
    }

    private static object? ReadTowerResult(IntPtr presenter, MasterGetters masters)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.TowerResultScreenModel" ||
            ReadScalarField(model, "<TowerId>k__BackingField") is not string towerId || string.IsNullOrWhiteSpace(towerId) ||
            ReadScalarField(model, "<Floor>k__BackingField") is not int floor || floor <= 0 ||
            ReadScalarField(model, "<IsWin>k__BackingField") is not bool isWin ||
            ReadScalarField(model, "<Score>k__BackingField") is not int score)
            return null;

        var view = ReadObjectField(presenter, "_view");
        var scoreVisible = IsVisibleCanvasGroup(ReadObjectField(view, "_scoreResultRoot"));
        var clearRankVisible = IsVisibleCanvasGroup(ReadObjectField(view, "_clearRankResultRoot"));
        TowerResultPhase? phase = (scoreVisible, clearRankVisible) switch
        {
            (true, false) => TowerResultPhase.Score,
            (false, true) => TowerResultPhase.ClearRank,
            _ => null,
        };

        var battleRank = ReadScalarField(model, "<BattleRank>k__BackingField") as int?;
        var cardId = ReadScalarField(model, "<IdolCardId>k__BackingField") as string;
        var rankings = ReadObjectField(view, "_rankingList");
        return new
        {
            towerId,
            floor,
            idolCard = string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, masters),
            isWin,
            score,
            battleRank = battleRank > 0 ? battleRank : null,
            clearRank = ReadScalarField(model, "<ClearRank>k__BackingField") as int?,
            maxClearRank = ReadScalarField(model, "<MaxClearRank>k__BackingField") as int?,
            phase,
            standings = phase == TowerResultPhase.Score ? ReadTowerResultStandings(rankings, masters) : null,
        };
    }

    private static List<object>? ReadTowerResultStandings(IntPtr presenter, MasterGetters masters)
    {
        if (ReadObjectTypeName(presenter) != "Campus.InGame.AuditionBattleResultRankingListPresenter" ||
            ReadReferenceCollection(ReadObjectField(presenter, "_itemModels")) is not { } items)
            return null;

        var standings = new List<object>(items.Length);
        foreach (var item in items)
        {
            var type = ReadObjectTypeName(item);
            if (type == "Campus.InGame.AuditionBattleResultRankingBorderListCellItemModel")
                continue;

            if (type != "Campus.InGame.AuditionBattleResultRankingCharacterListCellItemModel" ||
                ReadScalarField(item, "<Ranking>k__BackingField") is not int rank || rank <= 0 ||
                ReadScalarField(item, "<Parameter>k__BackingField") is not int score ||
                ReadScalarField(item, "<IsUser>k__BackingField") is not bool isPlayer)
                return null;

            standings.Add(new { rank, score, isPlayer, name = ReadTowerStandingName(item, masters.ProduceExamBattleNpcMob) });
        }

        return standings;
    }

    private static string? ReadTowerStandingName(IntPtr item, IntPtr npcMobMaster)
    {
        var character = ReadObjectField(item, "<Character>k__BackingField");
        if (ReadObjectTypeName(character) == "Campus.Common.Proto.Client.Master.Character")
            return ReadScalarGetter(character, "get_Name") as string;
        if (ReadScalarField(item, "<NpcMobId>k__BackingField") is not string npcId || string.IsNullOrWhiteSpace(npcId))
            return null;

        return ReadScalarField(ReadMasterEntry(npcMobMaster, npcId, NpcMobMasterName), "name_") as string;
    }
}
