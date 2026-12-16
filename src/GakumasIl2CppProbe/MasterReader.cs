using System.Reflection;
using System.Runtime.InteropServices;

namespace Doorstop;

public static partial class Entrypoint
{
    private sealed record MasterGetters(
        IntPtr Character, IntPtr Music, IntPtr IdolCard, IntPtr SupportCard, IntPtr Produce, IntPtr ProduceGroup,
        IntPtr Tower, IntPtr ProduceExamBattleNpcMob, IntPtr ProduceHighScore);

    private static readonly Dictionary<string, string> CharacterNames = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, MusicMetadata> MusicById = new(StringComparer.Ordinal);

    private static IntPtr FindMasterGetter(IntPtr gameImage, string methodName)
    {
        var manager = il2cpp_class_from_name(gameImage, "Campus.Common.Master", "MasterManager");
        if (manager == IntPtr.Zero)
            return IntPtr.Zero;

        var getter = il2cpp_class_get_method_from_name(manager, methodName, 0);
        return getter != IntPtr.Zero && (il2cpp_method_get_flags(getter, out _) & (uint)MethodAttributes.Static) != 0
            ? getter
            : IntPtr.Zero;
    }

    private static string? ReadCharacterId(IntPtr character) =>
        ReadObjectTypeName(character) == "Campus.Common.Proto.Client.Master.Character" &&
        ReadScalarField(character, "id_") is string id && !string.IsNullOrWhiteSpace(id) ? id : null;

    private static string? ReadCharacterName(IntPtr masterGetter, string? characterId)
    {
        if (string.IsNullOrWhiteSpace(characterId))
            return null;
        if (CharacterNames.TryGetValue(characterId, out var name))
            return name;

        var entry = ReadMasterEntry(masterGetter, characterId, "Character");
        if (entry == IntPtr.Zero || ReadScalarGetter(entry, "get_Name") is not string displayName ||
            string.IsNullOrWhiteSpace(displayName))
            return null;

        CharacterNames.Add(characterId, displayName);
        return displayName;
    }

    private static MusicMetadata? ReadMusicMetadata(IntPtr masterGetter, string musicId)
    {
        if (MusicById.TryGetValue(musicId, out var music))
            return music;
        var entry = ReadMasterEntry(masterGetter, musicId, "Music");
        if (entry == IntPtr.Zero)
            return null;

        music = ReadMusicMetadata(entry);
        MusicById.Add(musicId, music);
        return music;
    }

    private sealed record MusicMetadata(string? Title, string? DisplayTitle, string? Lyricist, string? Composer, string? Arranger);

    private static MusicMetadata ReadMusicMetadata(IntPtr entry) => new(
        ReadTrackText(entry, "title_"), ReadTrackText(entry, "displayTitle_"), ReadTrackText(entry, "lyrics_"),
        ReadTrackText(entry, "composer_"), ReadTrackText(entry, "arranger_"));

    private static IntPtr ReadMasterEntry(IntPtr masterGetter, string id, string tableName)
    {
        if (masterGetter == IntPtr.Zero)
            return IntPtr.Zero;

        var master = il2cpp_runtime_invoke(masterGetter, IntPtr.Zero, IntPtr.Zero, out var exception);
        if (exception != IntPtr.Zero || ReadObjectTypeName(master) != $"Campus.Common.Master.{tableName}Master")
            return IntPtr.Zero;

        var find = FindMasterLookup(il2cpp_object_get_class(master));
        if (find == IntPtr.Zero)
            return IntPtr.Zero;

        var key = il2cpp_string_new(id);
        if (key == IntPtr.Zero)
            return IntPtr.Zero;

        var entry = il2cpp_runtime_invoke(find, master, ref key, out exception);
        return exception == IntPtr.Zero && ReadObjectTypeName(entry) == $"Campus.Common.Proto.Client.Master.{tableName}" &&
            string.Equals(ReadScalarField(entry, "id_") as string, id, StringComparison.Ordinal) ? entry : IntPtr.Zero;
    }

    private static IntPtr FindMasterLookup(IntPtr masterClass)
    {
        for (var type = masterClass; type != IntPtr.Zero; type = il2cpp_class_get_parent(type))
        {
            var iterator = IntPtr.Zero;
            IntPtr method;
            while ((method = il2cpp_class_get_methods(type, ref iterator)) != IntPtr.Zero)
            {
                if (Marshal.PtrToStringUTF8(il2cpp_method_get_name(method)) == "FindByKey" &&
                    il2cpp_method_get_param_count(method) == 1 &&
                    (il2cpp_method_get_flags(method, out _) & (uint)MethodAttributes.Static) == 0 &&
                    (Il2CppTypeKind)il2cpp_type_get_type(il2cpp_method_get_param(method, 0)) == Il2CppTypeKind.String)
                    return method;
            }
        }

        return IntPtr.Zero;
    }

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr instance, ref IntPtr argument, out IntPtr exception);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_class_get_methods(IntPtr type, ref IntPtr iterator);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_method_get_name(IntPtr method);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint il2cpp_method_get_param_count(IntPtr method);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_method_get_param(IntPtr method, uint index);

    [DllImport(GameAssembly, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr il2cpp_string_new([MarshalAs(UnmanagedType.LPUTF8Str)] string value);
}
