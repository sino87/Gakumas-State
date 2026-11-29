namespace Doorstop;

public static partial class Entrypoint
{

    private static object? ReadProduceHistory(IntPtr presenter, SceneFields fields)
    {
        var history = ReadObjectField(presenter, "_produceHistory");
        if (ReadObjectTypeName(history) != "Campus.Common.Proto.Client.Common.ProduceHistory" ||
            ReadScalarField(history, "produceId_") is not string produceId || string.IsNullOrWhiteSpace(produceId))
            return null;

        var produce = ReadMasterEntry(fields.Masters.Produce, produceId, "Produce");
        var scenario = DescribeProduceMasterScenario(produce, out var scenarioKind);
        var idolCardId = ReadScalarField(history, "idolCardId_") as string;
        var auditionData = ReadObjectField(history, "auditions_");

        return new
        {
            produceId,
            scenario,
            idolCard = string.IsNullOrWhiteSpace(idolCardId) ? null : ReadIdolCardDetails(idolCardId, fields.Masters),
            score = ReadScalarField(history, "score_") as int?,
            grade = ReadScalarField(history, "grade_") as int?,
            isSelf = ReadScalarField(presenter, "_isSelf") as bool?,
            canReplay = ReadScalarField(presenter, "_enableReplayButton") as bool?,
            origin = ReadExamReplayOrigin(ReadObjectField(presenter, "<ReplayReturnTransitionData>k__BackingField")),
            auditions = ReadProduceHistoryAuditions(auditionData, produce, scenarioKind, fields.LocalizedTextLookup),
        };
    }

    private static List<object>? ReadProduceHistoryAuditions(IntPtr data, IntPtr produce, int? scenarioKind, IntPtr localizedTextLookup)
    {
        if (ReadObjectTypeName(data) != "Google.Protobuf.Collections.RepeatedField`1" ||
            ReadScalarField(data, "count") is not int count ||
            ReadReferenceArray(ReadObjectField(data, "array"), count, MaxReferenceCollectionSize) is not { } items)
            return null;

        var auditions = new List<object>(items.Length);
        foreach (var item in items)
        {
            if (ReadScalarField(item, "stepType_") is not int stepType || stepType <= 0)
                return null;

            var (round, roundName) = ReadExamRound(produce, scenarioKind, stepType, localizedTextLookup);
            var rank = ReadScalarField(item, "rank_") as int?;
            auditions.Add(new { stepType, round, roundName, rank = rank > 0 ? rank : null, score = ReadScalarField(item, "score_") as int? });
        }

        return auditions;
    }
}
