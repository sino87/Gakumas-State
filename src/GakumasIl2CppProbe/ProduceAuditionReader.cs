using System.Reflection;
using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const int AuditionMid2 = 17;

    private static IntPtr FindProduceAuditionNameLookup(IntPtr gameImage, string methodName, int parameterCount)
    {
        var utility = il2cpp_class_from_name(gameImage, "Campus.InGame.Schedule", "ScheduleStepUtility");
        var method = utility == IntPtr.Zero ? IntPtr.Zero : il2cpp_class_get_method_from_name(utility, methodName, parameterCount);
        if (method == IntPtr.Zero || (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) == 0 ||
            (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_return_type(method)) != Il2CppTypeKind.String ||
            (parameterCount == 4 && (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_param(method, 3)) != Il2CppTypeKind.Boolean))
            return IntPtr.Zero;

        string[] parameterTypes = { "ProduceStepType", "ProduceType", "ProduceSplitType" };
        for (var index = 0; index < parameterTypes.Length; index++)
        {
            var expected = il2cpp_class_from_name(gameImage, "Campus.Common.Proto.Client.Enums", parameterTypes[index]);
            if (expected == IntPtr.Zero || il2cpp_class_from_type(il2cpp_method_get_param(method, (uint)index)) != expected)
                return IntPtr.Zero;
            var underlying = il2cpp_class_enum_basetype(expected);
            if (underlying == IntPtr.Zero || (Il2CppTypeKind)il2cpp_type_get_type(underlying) != Il2CppTypeKind.Int32)
                return IntPtr.Zero;
        }

        return method;
    }

    private static string? ReadProduceAuditionName(WindowPath? window, IntPtr produce, int? scenarioKind, int? stepType, SceneFields fields)
    {
        if (window is not { Presenter: var presenter, Current: var current, Exam: var exam })
            return null;

        var step = presenter switch
        {
            ScreenIds.ProduceAuditionSelectScreen => ReadScalarField(ReadObjectField(current, "_model"), "<CurrentAuditionStepType>k__BackingField") as int?,
            ScreenIds.AuditionBattleStartScreen => stepType,
            ScreenIds.ExamScreen => ReadProduceExamStep(exam) ?? stepType,
            ScreenIds.AuditionBattleResultScreen => ReadScalarField(ReadObjectField(current, "_model"), "<StepType>k__BackingField") as int?,
            ScreenIds.AuditionBattleResultHifScreen => ReadScalarField(ReadObjectField(current, "_view"), "_stepType") as int?,
            _ => null,
        };
        if (step is not (AuditionMid1 or AuditionMid2 or AuditionFinal))
            return null;

        if (presenter == ScreenIds.AuditionBattleStartScreen)
        {
            var view = ReadObjectField(current, "_view");
            var displayedName = ReadVisibleCampusText(ReadObjectField(view, "_auditionTitleHifText")) ??
                ReadVisibleCampusText(ReadObjectField(view, "_auditionTitleNiaText")) ??
                ReadVisibleCampusText(ReadObjectField(view, "_auditionTitleText"));
            if (displayedName is not null)
                return displayedName;
        }

        return ReadProduceAuditionStepName(produce, scenarioKind, step.Value, fields, preferHeaderName: false);
    }

    private static int? ReadProduceAuditionRound(IntPtr produce, int? scenarioKind, int? step)
    {
        if (scenarioKind != HatsuboshiIdolFestival || ReadScalarField(produce, "produceSplitType_") is not ProduceSplitFinal)
            return null;
        return step switch { AuditionMid1 => 1, AuditionFinal => 2, _ => null };
    }

    private static int? ReadProduceExamStep(ExamParameter? exam)
    {
        if (exam is not { Instance: var parameter })
            return null;

        var getter = il2cpp_class_get_method_from_name(il2cpp_object_get_class(parameter), "get_StepType", 0);
        if (getter == IntPtr.Zero || il2cpp_method_get_param_count(getter) != 0 ||
            (il2cpp_method_get_flags(getter, out _) & (uint)MethodAttributes.Static) != 0)
            return null;

        var returnType = il2cpp_method_get_return_type(getter);
        if ((Il2CppTypeKind)il2cpp_type_get_type(returnType) != Il2CppTypeKind.ValueType)
            return null;

        var stepClass = il2cpp_class_from_type(returnType);
        if (stepClass == IntPtr.Zero ||
            Marshal.PtrToStringUTF8(il2cpp_class_get_namespace(stepClass)) != "Campus.Common.Proto.Client.Enums" ||
            Marshal.PtrToStringUTF8(il2cpp_class_get_name(stepClass)) != "ProduceStepType")
            return null;

        var underlying = il2cpp_class_enum_basetype(stepClass);
        return underlying != IntPtr.Zero && (Il2CppTypeKind)il2cpp_type_get_type(underlying) == Il2CppTypeKind.Int32
            ? DecodeScalar(InvokeObjectGetter(parameter, getter), returnType) as int? : null;
    }

    private static string? ReadProduceAuditionStepName(IntPtr produce, int? scenarioKind, int step, SceneFields fields, bool preferHeaderName)
    {
        if (step is not (AuditionMid1 or AuditionMid2 or AuditionFinal) ||
            scenarioKind is not int produceType || ReadScalarField(produce, "produceSplitType_") is not int splitType)
            return null;

        if (preferHeaderName && fields.ProduceAuditionHeaderLookup != IntPtr.Zero &&
            InvokeProduceAuditionName(fields.ProduceAuditionHeaderLookup, step, produceType, splitType, hasSummarizeStep: false) is { } header)
            return header;

        var (_, roundName) = ReadExamRound(produce, scenarioKind, step, fields.LocalizedTextLookup);
        if (roundName is not null)
            return roundName;

        return fields.ProduceAuditionNameLookup == IntPtr.Zero ? null :
            InvokeProduceAuditionName(fields.ProduceAuditionNameLookup, step, produceType, splitType, hasSummarizeStep: true);
    }

    private static unsafe string? InvokeProduceAuditionName(IntPtr method, int step, int produceType, int splitType, bool hasSummarizeStep)
    {
        byte summarizeStep = 0;
        IntPtr* arguments = stackalloc IntPtr[hasSummarizeStep ? 4 : 3];
        arguments[0] = (IntPtr)(&step);
        arguments[1] = (IntPtr)(&produceType);
        arguments[2] = (IntPtr)(&splitType);
        if (hasSummarizeStep)
            arguments[3] = (IntPtr)(&summarizeStep);
        var value = il2cpp_runtime_invoke(method, IntPtr.Zero, (IntPtr)arguments, out var exception);
        return exception == IntPtr.Zero && DecodeScalar(value, il2cpp_method_get_return_type(method)) is string name &&
            !string.IsNullOrWhiteSpace(name) ? name : null;
    }
}
