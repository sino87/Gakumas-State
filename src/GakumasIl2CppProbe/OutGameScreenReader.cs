using System.Reflection;
using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private const int MaxWindowDepth = 12;
    private const int MaxNavigationStackSize = 128;

    private readonly record struct NavigationNode(IntPtr Instance, string Presenter);
    private readonly record struct WindowPath(IntPtr Current, IntPtr Previous, string? Presenter, List<string> Path, string? ChildrenType,
        bool IsGashaTabChild = false, List<NavigationNode>? NavigationStack = null)
    {
        public ExamParameter? Exam { get; init; }
    }

    private static WindowPath ReadWindowPath(IntPtr scene, bool includeNavigationStack = true)
    {
        var path = new List<string>();
        var current = scene;
        var previous = IntPtr.Zero;
        var presenter = ReadObjectTypeName(current);
        var navigationStack = includeNavigationStack && presenter == ScreenIds.OutGameScene
            ? new List<NavigationNode>() : null;
        string? childrenType = null;
        var isGashaTabChild = false;
        for (var depth = 0; depth < MaxWindowDepth; depth++)
        {
            var children = ReadObjectField(current, "_children");
            if (children == IntPtr.Zero)
                break;

            childrenType ??= ReadObjectTypeName(children);
            var (child, sibling, isGashaPreview) = ReadTopWindowNodes(
                children, presenter == ScreenIds.HomeWindow, navigationStack, depth);
            if (child == IntPtr.Zero || child == current)
                break;

            current = child;
            previous = sibling;
            presenter = ReadObjectTypeName(current);
            if (presenter is null)
                break;

            isGashaTabChild |= isGashaPreview || presenter == ScreenIds.GashaWindow;
            path.Add(presenter);
            navigationStack?.Add(new(current, presenter));
        }

        return new(current, previous, presenter, path, childrenType, isGashaTabChild, navigationStack);
    }

    private static object ReadWindowScreen(WindowPath window, SceneFields fields, object? photography, object? examReplay, int? inGameMode)
    {
        var (current, previous, presenter, path, childrenType, isGashaTabChild, navigationStack) = window;
        ReadOnlySpan<NavigationNode> activeNavigation = navigationStack is null ? ReadOnlySpan<NavigationNode>.Empty :
            CollectionsMarshal.AsSpan(navigationStack)[NavigationScope.FindStart(navigationStack, static node => node.Presenter)..];
        var homeTop = navigationStack?.FindLast(node => node.Presenter == ScreenIds.HomeTopScreen).Instance ?? IntPtr.Zero;
        var pageGroup = ReadObjectField(homeTop, "_pageGroup");
        var navigationHomePage = ReadScalarField(pageGroup, "<CurrentPageType>k__BackingField") as int?;
        var (navigationCharacterId, navigationCharacterName) = ReadNavigationCharacter(activeNavigation, fields.Masters.Character);
        var homePage = presenter == ScreenIds.HomeTopScreen ? navigationHomePage : null;
        object? story = null;
        object? gasha = null;
        object? idolCard = null;
        object? supportCard = null;
        var (eventTitle, title) = ReadEventPageTitles(window, activeNavigation, fields);
        title ??= presenter switch
        {
            ScreenIds.InviteCodePublicationScreen =>
                ReadLocalizedTitle(fields.LocalizedTextLookup, "invite.code_publication.title"),
            ScreenIds.PresentTopScreen =>
                ReadLocalizedTitle(fields.LocalizedTextLookup, "present.top.title"),
            _ => null,
        };
        var overlay = ReadScreenOverlay(fields);
        var (topsTitle, topsPageTitle) = ReadTopsTitles(window, activeNavigation, title);
        if (homePage == GashaPageType)
            gasha = ReadSelectedGasha(pageGroup, fields.GashaInfoType);
        if (presenter == ScreenIds.StoryPlayerScreen)
            story = ReadStory(current, previous, fields, navigationStack);
        var idolStory = presenter switch
        {
            ScreenIds.StoryIdolScreen => ReadIdolStorySelection(current, fields.Masters.Character),
            ScreenIds.StoryPlayerScreen when story is not null => ReadIdolStorySelection(previous, fields.Masters.Character),
            _ => null,
        };
        if (presenter == ScreenIds.CardIdolCardDetailScreen)
            idolCard = ReadIdolCard(current, fields.Masters);
        if (presenter == ScreenIds.CardSupportCardDetailScreen)
            supportCard = ReadSupportCard(current, fields.Masters.SupportCard);

        var contestSlot = presenter == ScreenIds.PvpRateSlotEditScreen ? ReadContestSlot(current, fields) : null;
        var contestLineup = presenter is ScreenIds.PvpRateUnitEditScreen or ScreenIds.PvpRateBattleConfirmScreen
            ? ReadContestLineup(current, fields)
            : null;
        var contestResult = presenter switch
        {
            ScreenIds.ContestTotalResultScreen => ReadContestResult(fields.ContestManagerType, isHistory: false),
            ScreenIds.ContestHistoryResultScreen => ReadContestResult(fields.ContestManagerType, isHistory: true),
            _ => null,
        };
        var produceSetup = presenter == ScreenIds.ProduceStartScreen ? ReadProduceSetup(current, fields) : null;
        var producePreparationScenario = presenter == ScreenIds.ProduceStartScreen
            ? null : ReadProducePreparationScenario(activeNavigation, fields.ProduceInfoType);
        var auditionResult = presenter == ScreenIds.AuditionBattleResultScreen ? ReadAuditionResult(current) : null;
        var musicPlayer = presenter == ScreenIds.MusicPlayerScreen ? ReadMusicPlayer(current, fields.Masters.Music) : null;
        var mediaTop = presenter == ScreenIds.MediaTopScreen ? ReadMediaTop(current) : null;
        var mediaMoviePlayback = presenter == ScreenIds.MediaMoviePlayScreen ? ReadMediaMoviePlayback(current, activeNavigation) : null;
        var producerRanking = presenter == ScreenIds.ProducerRankingCharacterDetailScreen ? ReadProducerRankingCharacterDetail(current) : null;
        var producerRankingList = presenter == ScreenIds.ProducerRankingCharacterRankingScreen ? ReadProducerRankingList(current) : null;
        var tower = presenter == ScreenIds.TowerStageScreen ? ReadTowerStage(current, fields.Masters) : null;
        var towerStageRanking = presenter == ScreenIds.TowerStageRankingTopScreen ? ReadTowerStageRanking(current, fields.Masters) : null;
        var towerResult = presenter == ScreenIds.TowerResultScreen ? ReadTowerResult(current, fields.Masters) : null;
        var achievementIdol = presenter == ScreenIds.AchievementIdolListScreen
            ? ReadAchievementIdol(current) : null;
        var idolDearnessMap = presenter == ScreenIds.IdolDearnessLevelListScreen ? ReadIdolDearnessMap(current) : null;
        var towerChallenge = presenter switch
        {
            ScreenIds.TowerBattleConfirmScreen => ReadTowerPreparation(current, fields),
            ScreenIds.ExamScreen when inGameMode == TowerMode && examReplay is null => ReadTowerExam(window, fields.Masters),
            _ => null,
        };
        var seminarName = inGameMode == SeminarMode && presenter == ScreenIds.ExamScreen && examReplay is null
            ? ReadSeminarName(current) : null;
        return new { presenter, title, topsTitle, topsPageTitle, overlay, homePage, isGashaTabChild, story, idolStory, eventTitle, gasha, idolCard, supportCard, contestSlot, contestLineup,
            contestResult, produceSetup, producePreparationScenario, auditionResult, musicPlayer, mediaTop, mediaMoviePlayback,
            photography, producerRanking, producerRankingList, examReplay,
            tower, towerStageRanking, towerChallenge, towerResult, seminarName, achievementIdol, idolDearnessMap, path, childrenType,
            navigationStack = navigationStack?.Select(node => node.Presenter).ToArray(), navigationHomePage,
            navigationCharacterId, navigationCharacterName,
            previousPresenter = ReadObjectTypeName(previous) };
    }

    private static (string? Title, string? PageTitle) ReadTopsTitles(
        WindowPath window, ReadOnlySpan<NavigationNode> navigation, string? title)
    {
        if (window.Presenter == ScreenIds.StoryPlayerScreen && window.NavigationStack is { } stack &&
            !navigation.IsEmpty && navigation[0].Presenter == ScreenIds.StoryWindow)
        {
            var end = stack.Count - navigation.Length;
            var start = NavigationScope.FindStart(stack, static node => node.Presenter, end);
            navigation = CollectionsMarshal.AsSpan(stack)[start..end];
        }
        if (navigation.IsEmpty || navigation[0].Presenter != ScreenIds.RefinePrepareWindow)
            return default;
        string? pageTitle = null;
        var pageResolved = false;
        for (var index = navigation.Length - 1; index >= 0; index--)
        {
            var node = navigation[index];
            var kind = TopsScreenCatalog.GetKind(node.Presenter);
            if (kind == GameScreenKind.TopsTop)
                return (ReadNavigationHeading(node, window.Current, title), pageTitle);
            if (pageResolved || kind is null or GameScreenKind.Unknown)
                continue;
            pageTitle = TopsScreenCatalog.HasPageTitle(kind.Value) ? ReadNavigationHeading(node, window.Current, title) : null;
            pageResolved = true;
        }
        return (null, pageTitle);
    }

    private static string? ReadNavigationHeading(NavigationNode node, IntPtr current, string? title)
    {
        if (node.Instance == current)
            return title;
        var titleView = ReadObjectField(ReadObjectField(node.Instance, "_view"), "_overlayTitleView");
        var text = ReadObjectField(titleView, "_mainText");
        return ReadCampusText(text);
    }

    private static string? ReadSeminarName(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        var info = ReadObjectField(model, "<SeminarInfo>k__BackingField");
        return ReadObjectTypeName(info) == "Campus.Common.SeminarExamInfo"
            ? ReadScalarField(info, "<Description>k__BackingField") as string : null;
    }

    private static object? ReadProducePreparationScenario(ReadOnlySpan<NavigationNode> stack, IntPtr produceInfoType)
    {
        if (stack.IsEmpty || stack[0].Presenter != ScreenIds.ProducePrepareWindow)
            return null;

        for (var index = stack.Length - 1; index > 0; index--)
        {
            var node = stack[index];
            if (node.Presenter is ScreenIds.ProduceTopScreen or
                ScreenIds.ProduceDeckTemplateListScreen or ScreenIds.ProduceDeckTemplateEditScreen or
                ScreenIds.ProduceRankingTopScreen or ScreenIds.ProduceRankingListScreen)
                break;

            var field = node.Presenter switch
            {
                ScreenIds.ProduceIdolSelectScreen or ScreenIds.ProduceStartScreen or
                ScreenIds.ProduceSupportCardSelectListScreen => "<SelectInfo>k__BackingField",
                ScreenIds.ProduceSupportCardSelectScreen or ScreenIds.ProduceMemorySelectScreen => "_selectInfo",
                _ => null,
            };
            if (field is null)
                continue;

            var selection = ReadObjectField(ReadObjectField(node.Instance, "_model"), field);
            if (ReadObjectTypeName(selection) == "Campus.OutGame.ProduceSelectInfo")
                return ReadSelectedProduceScenario(selection, ReadSelectedProduceInfo(selection, produceInfoType), produceInfoType);
        }

        return null;
    }

    private static (string? Id, string? Name) ReadNavigationCharacter(ReadOnlySpan<NavigationNode> stack, IntPtr characterMaster)
    {
        for (var index = stack.Length - 1; index >= 0; index--)
        {
            var node = stack[index];
            switch (node.Presenter)
            {
                case ScreenIds.ProducerRankingCharacterRankingScreen:
                case ScreenIds.ProducerRankingCharacterDetailScreen:
                case ScreenIds.PictureBookLiveSelectScreen:
                case ScreenIds.IdolDearnessTopScreen:
                case ScreenIds.IdolDearnessWindow:
                case ScreenIds.TowerStageScreen:
                case ScreenIds.TowerBattleConfirmScreen:
                    var characterField = node.Presenter == ScreenIds.ProducerRankingCharacterRankingScreen
                        ? "<CurrentCharacter>k__BackingField" : "<Character>k__BackingField";
                    var character = ReadObjectField(ReadObjectField(node.Instance, "_model"), characterField);
                    return ReadObjectTypeName(character) == "Campus.Common.Proto.Client.Master.Character"
                        ? (ReadScalarField(character, "id_") as string, ReadScalarGetter(character, "get_Name") as string) : default;
                case ScreenIds.TowerStageRankingTopScreen:
                    var tower = ReadObjectField(ReadObjectField(node.Instance, "_model"), "<Tower>k__BackingField");
                    return ReadObjectTypeName(tower) == "Campus.Common.Proto.Client.Master.Tower" &&
                        ReadScalarField(tower, "characterId_") is string characterId && !string.IsNullOrWhiteSpace(characterId)
                        ? (characterId, ReadCharacterName(characterMaster, characterId)) : default;
                case ScreenIds.ProducerRankingTopScreen:
                case ScreenIds.TowerTopScreen:
                    return default;
            }
        }

        return default;
    }

    private static object? ReadAchievementIdol(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.OutGame.Achievement.AchievementIdolListScreenModel")
            return null;

        var character = ReadObjectGetter(model, "get_CurrentCharacter");
        if (ReadCharacterId(character) is not { } characterId)
            return null;

        return new { characterId, characterName = ReadScalarGetter(character, "get_Name") as string };
    }

    private static string? ReadOverlayTitle(IntPtr titleView)
    {
        if (ReadObjectTypeName(titleView) != "Campus.Common.OverlayTitleView")
            return null;

        var group = ReadObjectField(titleView, "_rootCanvasGroup");
        if (group != IntPtr.Zero && !IsVisibleCanvasGroup(group))
            return null;

        return ReadVisibleCampusText(ReadObjectField(titleView, "_mainText"));
    }

    private static string? ReadVisibleCampusText(IntPtr text, bool useTextGetter = false) =>
        ReadCampusText(text, useTextGetter, requireActive: true);

    private static string? ReadCampusText(IntPtr text, bool useTextGetter = false, bool requireActive = false)
    {
        if (ReadObjectTypeName(text) != "Campus.Common.CampusText" ||
            (requireActive && ReadScalarGetter(text, "get_isActiveAndEnabled") is not true))
            return null;

        var value = useTextGetter ? ReadScalarGetter(text, "get_text") : ReadScalarField(text, "m_text");
        return value is string displayed && !string.IsNullOrWhiteSpace(displayed) ? displayed : null;
    }

    private static IntPtr FindLocalizedTextLookup(IntPtr domain)
    {
        var image = FindImage(domain, "quaunity-ui.Runtime.dll");
        if (image == IntPtr.Zero)
            return IntPtr.Zero;

        var type = il2cpp_class_from_name(image, "Qua.UI", "I18nHelper");
        if (type == IntPtr.Zero)
            return IntPtr.Zero;

        var lookup = il2cpp_class_get_method_from_name(type, "Get", 1);
        return lookup != IntPtr.Zero &&
            (il2cpp_method_get_flags(lookup, out _) & (uint)MethodAttributes.Static) != 0 &&
            (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_param(lookup, 0)) == Il2CppTypeKind.String &&
            (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_return_type(lookup)) == Il2CppTypeKind.String
            ? lookup : IntPtr.Zero;
    }

    private static string? ReadLocalizedTitle(IntPtr lookup, string key)
    {
        if (lookup == IntPtr.Zero)
            return null;

        var argument = il2cpp_string_new(key);
        if (argument == IntPtr.Zero)
            return null;

        var value = il2cpp_runtime_invoke(lookup, IntPtr.Zero, ref argument, out var exception);
        return exception == IntPtr.Zero && DecodeScalar(value, il2cpp_method_get_return_type(lookup)) is string text &&
            !string.IsNullOrWhiteSpace(text) && !string.Equals(text, key, StringComparison.Ordinal) ? text : null;
    }

    private static object? ReadAuditionResult(IntPtr presenter)
    {
        var model = ReadObjectField(presenter, "_model");
        if (ReadObjectTypeName(model) != "Campus.InGame.Exam.AuditionBattleResultScreenModel" ||
            ReadScalarField(model, "<StepType>k__BackingField") is not int kind || kind <= 0 ||
            ReadScalarField(model, "<IsWin>k__BackingField") is not bool isWin ||
            ReadScalarField(model, "<Score>k__BackingField") is not int score)
            return null;

        return new { kind, isWin, score };
    }

    private static object? ReadStory(IntPtr presenter, IntPtr previous, SceneFields fields, List<NavigationNode>? navigation)
    {
        if (ReadScalarField(presenter, "_wasEndOrSkip") is true)
            return null;

        var data = ReadObjectField(ReadObjectField(presenter, "_model"), "<Story>k__BackingField");
        if (data == IntPtr.Zero)
            return null;

        var dataType = ReadObjectTypeName(data);
        var title = ReadScalarGetter(data, "get_Title") as string;
        var kind = ReadScalarGetter(data, "get_StoryPlayerType") as int?;
        var characterId = ReadScalarField(data, "_characterId") as string;
        var characterName = ReadCharacterName(fields.Masters.Character, characterId);
        var dearnessLevel = ReadScalarField(data, "_dearnessLevel") as int?;
        var storyId = ReadScalarField(data, "id_") as string;
        var eventTitle = dataType == "Campus.OutGame.Data.CustomStoryData"
            ? ReadHighScoreEventStoryTitle(data, navigation, fields)
            : string.IsNullOrEmpty(storyId) ? null : ReadEventTitle(previous, storyId);
        var supportCard = string.IsNullOrEmpty(storyId) ? null : ReadStorySupportCard(previous, storyId);
        var progress = ReadStoryProgress(presenter);

        return new { title, kind, dataType, characterId, characterName, dearnessLevel, storyId, eventTitle, supportCard, progress };
    }

    private static (IntPtr Current, IntPtr Previous, bool IsGashaPreview) ReadTopWindowNodes(
        IntPtr children, bool isHomeWindow, List<NavigationNode>? navigationStack, int depth)
    {
        if (ReadObjectTypeName(children) != "System.Collections.Generic.List`1")
            return default;

        var version = ReadScalarField(children, "_version") as int?;
        if (version is null || ReadScalarField(children, "_size") is not int count || count <= 0)
            return default;

        var items = ReadObjectField(children, "_items");
        if (GetReferenceArrayElementClass(items, count) == IntPtr.Zero)
            return default;

        var current = ReadReferenceArrayItem(items, count - 1);
        var previous = count > 1 ? ReadReferenceArrayItem(items, count - 2) : IntPtr.Zero;
        var isGashaPreview = isHomeWindow && count > 1 && IsGashaPreviewStack(items);
        var stackStart = navigationStack?.Count ?? 0;
        if (navigationStack is not null)
        {
            var first = Math.Max(0, count - MaxNavigationStackSize);
            for (var index = first; index < count - 1 && navigationStack.Count < MaxNavigationStackSize; index++)
                AppendPresenterBranch(ReadReferenceArrayItem(items, index), navigationStack, depth + 1);
        }

        if (version == ReadScalarField(children, "_version") as int?)
            return (current, previous, isGashaPreview);

        navigationStack?.RemoveRange(stackStart, navigationStack.Count - stackStart);
        return default;
    }

    private static void AppendPresenterBranch(IntPtr presenter, List<NavigationNode> stack, int depth)
    {
        for (; depth <= MaxWindowDepth && stack.Count < MaxNavigationStackSize; depth++)
        {
            if (ReadObjectTypeName(presenter) is not { } name)
                break;

            stack.Add(new(presenter, name));
            var (child, _, _) = ReadTopWindowNodes(ReadObjectField(presenter, "_children"), false, stack, depth);
            if (child == IntPtr.Zero || child == presenter)
                break;

            presenter = child;
        }
    }

    private static IntPtr GetReferenceArrayElementClass(IntPtr items, int count)
    {
        if (items == IntPtr.Zero || count <= 0)
            return IntPtr.Zero;

        var arrayClass = il2cpp_object_get_class(items);
        var elementClass = il2cpp_class_get_element_class(arrayClass);
        if (il2cpp_class_get_rank(arrayClass) != 1 || elementClass == IntPtr.Zero || il2cpp_class_is_valuetype(elementClass) ||
            il2cpp_array_element_size(arrayClass) != IntPtr.Size || (nuint)count > il2cpp_array_length(items))
            return IntPtr.Zero;

        return elementClass;
    }

    private static IntPtr ReadReferenceArrayItem(IntPtr items, int index) =>
        Marshal.ReadIntPtr(items, checked((int)il2cpp_array_object_header_size() + index * IntPtr.Size));

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_element_class(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern int il2cpp_class_get_rank(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool il2cpp_class_is_valuetype(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern int il2cpp_array_element_size(IntPtr type);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint il2cpp_array_length(IntPtr array);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint il2cpp_array_object_header_size();

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr instance, IntPtr arguments, out IntPtr exception);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_method_get_return_type(IntPtr method);
}
