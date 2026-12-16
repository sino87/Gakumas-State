using System.Reflection;
using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private sealed record ProgressFields(IntPtr Manager, IntPtr Instance, IntPtr Progress);
    private const int SelectNextStepStatus = 4;

    private enum ProduceCountdownUnit
    {
        Unknown,
        Week,
        Day,
    }

    private enum Il2CppTypeKind
    {
        Void = 0x01,
        Boolean = 0x02,
        Int32 = 0x08,
        Int64 = 0x0a,
        Single = 0x0c,
        Double = 0x0d,
        String = 0x0e,
        ValueType = 0x11,
    }

    private static ProgressFields? FindProgressFields(IntPtr gameImage)
    {
        var manager = il2cpp_class_from_name(gameImage, CampusNamespace, ManagerName);
        if (manager == IntPtr.Zero)
            return null;

        var instance = il2cpp_class_get_field_from_name(manager, "_instance");
        var progress = il2cpp_class_get_field_from_name(manager, "<_userProduceProgress>k__BackingField");
        if (instance == IntPtr.Zero || progress == IntPtr.Zero)
            return null;

        if (!IsStatic(instance) || IsStatic(progress))
            return null;

        return new ProgressFields(manager, instance, progress);
    }

    private static bool IsStatic(IntPtr field) =>
        (il2cpp_field_get_flags(field) & (int)FieldAttributes.Static) != 0;

    private static (object? Progress, string Probe, string? Error) ReadProduceProgress(
        ProgressFields? fields, SceneFields scene, WindowPath? window, ref object? lastProduceScenario)
    {
        try
        {
            var (progress, probe) = ReadUserProduceProgress(fields);
            if (progress == IntPtr.Zero)
                return (null, probe, null);

            var produceId = ReadScalarField(progress, "produceId_") as string;
            var idolCardId = ReadScalarField(progress, "idolCardId_") as string;
            var status = ReadScalarField(progress, "status_") as int?;
            var stepType = ReadScalarField(progress, "stepType_") as int?;
            var produce = ReadProduceMaster(produceId, scene.Masters);
            var scenario = ReadProduceScenario(progress, produce, scene.Masters, out var scenarioKind);
            if (scenario is not null)
                lastProduceScenario = scenario;
            return (new
            {
                characterId = ReadScalarField(progress, "characterId_"),
                idolCardId,
                idolCard = string.IsNullOrWhiteSpace(idolCardId) ? null : ReadIdolCardDetails(idolCardId, scene.Masters),
                produceId,
                status,
                stepType,
                stepNumber = ReadScalarField(progress, "stepNumber_"),
                isInterrupted = ReadScalarField(progress, "isInterrupted_"),
                scenario,
                week = ReadProduceWeek(progress, scenarioKind, scene.LocalizedTextLookup),
                auditionRound = ReadProduceAuditionRound(produce, scenarioKind, stepType),
                auditionName = ReadProduceAuditionName(window, produce, scenarioKind, stepType, scene),
                previousAuditionName = window?.Presenter == ScreenIds.ScheduleEventScreen && stepType is int previousStep
                    ? ReadProduceAuditionStepName(produce, scenarioKind, previousStep, scene, preferHeaderName: false) : null,
                nextAudition = ReadProduceNextAudition(progress, produce, scenarioKind, scene),
                actionOptions = status == SelectNextStepStatus ? ReadProduceActionOptions(window) : null,
            }, "ready", null);
        }
        catch (Exception error)
        {
            lastProduceScenario = null;
            return (null, "progress_read_failed", error.GetType().Name);
        }
    }

    private static (IntPtr Data, string Probe) ReadUserProduceProgress(ProgressFields? fields)
    {
        if (fields is null)
            return (IntPtr.Zero, "progress_fields_unavailable");

        var instance = il2cpp_field_get_value_object(fields.Instance, IntPtr.Zero);
        if (instance == IntPtr.Zero)
            return (IntPtr.Zero, "waiting_for_manager_instance");
        if (!il2cpp_class_is_assignable_from(fields.Manager, il2cpp_object_get_class(instance)))
            return (IntPtr.Zero, "unexpected_manager_type");

        var progress = il2cpp_field_get_value_object(fields.Progress, instance);
        return progress == IntPtr.Zero || ReadObjectTypeName(progress) == "Campus.Common.Proto.Client.Transaction.UserProduceProgress"
            ? (progress, "ready") : (IntPtr.Zero, "unexpected_progress_type");
    }

    private static IntPtr ReadProduceMaster(string? produceId, MasterGetters masters) =>
        string.IsNullOrEmpty(produceId) ? IntPtr.Zero : ReadMasterEntry(masters.Produce, produceId, "Produce");

    private static object? ReadProduceScenario(IntPtr progress, IntPtr produce, MasterGetters masters, out int? scenarioKind)
    {
        var groupId = ReadScalarField(progress, "produceGroupId_") as string;
        var group = string.IsNullOrEmpty(groupId) ? IntPtr.Zero : ReadMasterEntry(masters.ProduceGroup, groupId, "ProduceGroup");
        return DescribeProduceScenario(group, groupId, ReadScalarField(produce, "name_") as string, out scenarioKind);
    }

    private static object? ReadProduceSetup(IntPtr presenter, SceneFields fields)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.ProduceStartScreenModel")
            return null;

        var selection = ReadObjectField(model, "<SelectInfo>k__BackingField");
        if (ReadObjectTypeName(selection) != "Campus.OutGame.ProduceSelectInfo")
            return null;

        var produce = ReadSelectedProduceInfo(selection, fields.ProduceInfoType);
        var produceId = produce == IntPtr.Zero ? null : ReadInterfaceString(produce, fields.ProduceInfoType, "get_Id");

        var card = ReadObjectField(selection, "<UserIdolCard>k__BackingField");
        var cardId = card != IntPtr.Zero && fields.UserCardInfoType != IntPtr.Zero &&
            il2cpp_class_is_assignable_from(fields.UserCardInfoType, il2cpp_object_get_class(card))
            ? ReadInterfaceString(card, fields.UserCardInfoType, "get_CardId")
            : null;

        return new
        {
            produceId,
            scenario = ReadSelectedProduceScenario(selection, produce, fields.ProduceInfoType),
            idolCard = string.IsNullOrWhiteSpace(cardId) ? null : ReadIdolCardDetails(cardId, fields.Masters),
            supportCards = ReadProduceDeck(selection, fields, isMemory: false),
            memories = ReadProduceDeck(selection, fields, isMemory: true),
        };
    }

    private static IntPtr ReadSelectedProduceInfo(IntPtr selection, IntPtr produceInfoType)
    {
        var produce = ReadObjectField(selection, "<Produce>k__BackingField");
        return produce != IntPtr.Zero && produceInfoType != IntPtr.Zero &&
            il2cpp_class_is_assignable_from(produceInfoType, il2cpp_object_get_class(produce)) ? produce : IntPtr.Zero;
    }

    private static object? ReadSelectedProduceScenario(IntPtr selection, IntPtr produce, IntPtr produceInfoType)
    {
        var group = ReadObjectField(selection, "<ProduceGroup>k__BackingField");
        if (ReadObjectTypeName(group) != "Campus.Common.Proto.Client.Master.ProduceGroup")
            group = IntPtr.Zero;

        var difficultyName = produce == IntPtr.Zero ? null : ReadInterfaceString(produce, produceInfoType, "get_Name");
        return DescribeProduceScenario(group, ReadScalarField(group, "id_") as string, difficultyName, out _);
    }

    private static object? DescribeProduceScenario(IntPtr group, string? groupId, string? difficultyName, out int? kind)
    {
        kind = ReadScalarField(group, "type_") as int?;
        return group == IntPtr.Zero && string.IsNullOrWhiteSpace(difficultyName)
            ? null
            : new { groupId, name = ReadScalarField(group, "name_"), kind, difficultyName };
    }

    private static object? DescribeProduceMasterScenario(IntPtr produce, out int? kind)
    {
        var group = ReadObjectGetter(produce, "GetProduceGroup");
        if (ReadObjectTypeName(group) != "Campus.Common.Proto.Client.Master.ProduceGroup")
            group = IntPtr.Zero;

        return DescribeProduceScenario(group, ReadScalarField(group, "id_") as string,
            ReadScalarField(produce, "name_") as string, out kind);
    }

    private static object? ReadProduceWeek(IntPtr progress, int? scenarioKind, IntPtr localizedTextLookup)
    {
        var week = ReadProduceTuple(progress, "GetWeekData");
        if (ReadScalarField(week, "Item1") is not int current || ReadScalarField(week, "Item2") is not int total ||
            current <= 0 || total < current)
            return null;

        var suffixKey = GetProducePeriodUnit(scenarioKind) switch
        {
            ProduceCountdownUnit.Week => "produce.schedule.step_number.suffix.week",
            ProduceCountdownUnit.Day => "produce.schedule.step_number.suffix.day",
            _ => null,
        };
        var suffix = suffixKey is null ? null : ReadLocalizedTitle(localizedTextLookup, suffixKey);
        return new { current, total, suffix };
    }

    private static object? ReadProduceNextAudition(IntPtr progress, IntPtr produce, int? scenarioKind, SceneFields fields)
    {
        var audition = ReadProduceTuple(progress, "GetNextTargetAudition");
        if (ReadScalarField(audition, "Item1") is not int kind || kind <= 0 ||
            ReadScalarField(audition, "Item2") is not int remaining || remaining < 0)
            return null;

        var name = ReadProduceAuditionStepName(produce, scenarioKind, kind, fields, preferHeaderName: true);
        return new { kind, remaining, unit = GetProducePeriodUnit(scenarioKind), name };
    }

    private static ProduceCountdownUnit GetProducePeriodUnit(int? scenarioKind) => scenarioKind switch
    {
        1 or 2 => ProduceCountdownUnit.Week,
        HatsuboshiIdolFestival => ProduceCountdownUnit.Day,
        _ => ProduceCountdownUnit.Unknown,
    };

    private static IntPtr ReadProduceTuple(IntPtr progress, string methodName)
    {
        var method = il2cpp_class_get_method_from_name(il2cpp_object_get_class(progress), methodName, 0);
        var result = InvokeObjectGetter(progress, method);
        return ReadObjectTypeName(result) == "System.ValueTuple`2" ? result : IntPtr.Zero;
    }

    private static IntPtr FindInstanceField(IntPtr instance, string name)
    {
        if (instance == IntPtr.Zero)
            return IntPtr.Zero;

        var field = il2cpp_class_get_field_from_name(il2cpp_object_get_class(instance), name);
        return field != IntPtr.Zero && !IsStatic(field) ? field : IntPtr.Zero;
    }

    private static IntPtr ReadObjectField(IntPtr instance, string name)
    {
        var field = FindInstanceField(instance, name);
        return field == IntPtr.Zero ? IntPtr.Zero : il2cpp_field_get_value_object(field, instance);
    }

    private static object? ReadScalarField(IntPtr instance, string name)
    {
        var field = FindInstanceField(instance, name);
        if (field == IntPtr.Zero)
            return null;

        var value = il2cpp_field_get_value_object(field, instance);
        return DecodeScalar(value, il2cpp_field_get_type(field));
    }

    private static object? DecodeScalar(IntPtr value, IntPtr valueType)
    {
        if (value == IntPtr.Zero)
            return null;

        var kind = (Il2CppTypeKind)il2cpp_type_get_type(valueType);
        if (kind == Il2CppTypeKind.String)
        {
            var length = il2cpp_string_length(value);
            return length is >= 0 and <= 512 ? Marshal.PtrToStringUni(il2cpp_string_chars(value), length) : null;
        }

        if (kind == Il2CppTypeKind.ValueType)
        {
            var underlying = il2cpp_class_enum_basetype(il2cpp_object_get_class(value));
            if (underlying == IntPtr.Zero)
                return null;

            kind = (Il2CppTypeKind)il2cpp_type_get_type(underlying);
        }

        return kind switch
        {
            Il2CppTypeKind.Boolean => Marshal.ReadByte(il2cpp_object_unbox(value)) != 0,
            Il2CppTypeKind.Int32 => Marshal.ReadInt32(il2cpp_object_unbox(value)),
            Il2CppTypeKind.Int64 => Marshal.ReadInt64(il2cpp_object_unbox(value)),
            Il2CppTypeKind.Single => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(il2cpp_object_unbox(value))),
            Il2CppTypeKind.Double => BitConverter.Int64BitsToDouble(Marshal.ReadInt64(il2cpp_object_unbox(value))),
            _ => null,
        };
    }

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_field_from_name(IntPtr type, string name);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern int il2cpp_field_get_flags(IntPtr field);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_field_get_value_object(IntPtr field, IntPtr instance);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_field_get_type(IntPtr field);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern int il2cpp_type_get_type(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool il2cpp_class_is_assignable_from(IntPtr type, IntPtr candidate);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_object_get_class(IntPtr value);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_thread_attach(IntPtr domain);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern void il2cpp_thread_detach(IntPtr thread);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_enum_basetype(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern int il2cpp_string_length(IntPtr value);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_string_chars(IntPtr value);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_object_unbox(IntPtr value);
}
