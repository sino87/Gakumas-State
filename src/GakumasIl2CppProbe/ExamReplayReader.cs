namespace Doorstop;

public static partial class Entrypoint
{
    private const int ProduceSplitFinal = 2;
    private const int HatsuboshiIdolFestival = 3;
    private const int AuditionMid1 = 16;
    private const int AuditionFinal = 18;
    private const int ProducerRankingReplayOrigin = 1;
    private const int ProduceScenarioRankingReplayOrigin = 2;
    private const int TopsRankingReplayOrigin = 3;

    private static object? ReadExamReplay(IntPtr presenter, ExamParameter? exam, SceneFields fields)
    {
        var context = ReadObjectGetter(presenter, "get_ReplayContext");
        var hasContext = ReadObjectTypeName(context) == "Campus.InGame.Exam.ExamReplayContext";
        var parameter = exam?.Instance ?? IntPtr.Zero;
        var isReplayParameter = exam?.IsReplay is true;
        if (!hasContext && !isReplayParameter)
            return null;

        if (!hasContext)
            context = IntPtr.Zero;

        var produceId = ReadScalarField(context, "<ProduceId>k__BackingField") as string;
        var parameterProduceId = ReadScalarField(parameter, "<ProduceId>k__BackingField") as string;
        var matchesReplay = !string.IsNullOrWhiteSpace(produceId) && produceId == parameterProduceId;
        var conflictsWithReplay = !string.IsNullOrWhiteSpace(produceId) && !string.IsNullOrWhiteSpace(parameterProduceId) && !matchesReplay;
        if (conflictsWithReplay || (!matchesReplay && !isReplayParameter))
            parameter = IntPtr.Zero;
        if (string.IsNullOrWhiteSpace(produceId) && parameter != IntPtr.Zero)
            produceId = parameterProduceId;

        var characterId = ReadScalarField(parameter, "<CharacterId>k__BackingField") as string;
        var produce = string.IsNullOrWhiteSpace(produceId) ? IntPtr.Zero : ReadMasterEntry(fields.Masters.Produce, produceId, "Produce");
        var scenario = DescribeProduceMasterScenario(produce, out var scenarioKind);
        var step = ReadScalarField(context, "<StepType>k__BackingField") as int?;
        if (step == 0)
            step = null;

        var (round, roundName) = ReadExamRound(produce, scenarioKind, step, fields.LocalizedTextLookup);
        var origin = ReadExamReplayOrigin(ReadObjectField(context, "<ReturnTransitionData>k__BackingField"));
        return new
        {
            produceId,
            scenario,
            characterId,
            characterName = ReadCharacterName(fields.Masters.Character, characterId),
            stepType = step,
            round,
            roundName,
            origin,
            topsTitle = origin == TopsRankingReplayOrigin ? ReadLocalizedTitle(fields.LocalizedTextLookup, "refine.prepare.top.title") : null,
        };
    }

    private static (int? Round, string? Name) ReadExamRound(IntPtr produce, int? scenarioKind, int? step, IntPtr localizedTextLookup)
    {
        var round = ReadProduceAuditionRound(produce, scenarioKind, step);
        return round switch
        {
            1 => (round, ReadLocalizedTitle(localizedTextLookup, "produce.hif.audition.final.audition_mid1.title")),
            2 => (round, ReadLocalizedTitle(localizedTextLookup, "produce.hif.audition.final.audition_final.title")),
            _ => default,
        };
    }

    private static int? ReadExamReplayOrigin(IntPtr returnData)
    {
        var type = ReadObjectTypeName(returnData);
        if (type != "Qua.UI.TransitionTree")
            return GetRankingReplayOrigin(type);

        var remainingNodes = 64;
        return FindRankingReplayOrigin(returnData, ref remainingNodes);
    }

    private static int? FindRankingReplayOrigin(IntPtr parent, ref int remainingNodes)
    {
        var children = ReadReferenceCollection(ReadObjectField(parent, "<Children>k__BackingField"));
        if (children is null)
            return null;

        foreach (var node in children)
        {
            if (remainingNodes-- <= 0)
                break;
            if (ReadObjectTypeName(node) != "Qua.UI.TransitionNode")
                continue;

            var origin = GetRankingReplayOrigin(ReadObjectTypeName(ReadObjectField(node, "<Param>k__BackingField"))) ??
                FindRankingReplayOrigin(node, ref remainingNodes);
            if (origin is not null)
                return origin;
        }

        return null;
    }

    private static int? GetRankingReplayOrigin(string? type) => type switch
    {
        "Campus.OutGame.ProducerRankingTopTransitionParam" or
        "Campus.OutGame.ProducerRankingCharacterRankingScreenTransitionParam" or
        "Campus.OutGame.ProducerRankingCharacterDetailTransitionParam" or
        "Campus.OutGame.ProducerRankingRecommendReplayScreenTransitionParam" or
        "Campus.OutGame.ProducerRankingRecommendReplayReturnData" => ProducerRankingReplayOrigin,
        "Campus.OutGame.ProduceRankingTopTransitionParam" or
        "Campus.OutGame.ProduceRankingListTransitionParam" or
        "Campus.OutGame.ProduceRankingTransitionData" => ProduceScenarioRankingReplayOrigin,
        "Campus.OutGame.RefineRankingScreenTransitionParam" => TopsRankingReplayOrigin,
        _ => null,
    };
}
