#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef int (__stdcall *initialize_fn)(const char *, const char *, int, const char **, const char **, void **, unsigned int *);
typedef int (__stdcall *delegate_fn)(void *, unsigned int, const char *, const char *, const char *, void **);

static char *utf8(const wchar_t *value) {
    int size = WideCharToMultiByte(CP_UTF8, 0, value, -1, NULL, 0, NULL, NULL);
    char *buffer = malloc((size_t)size);
    if (!buffer || !WideCharToMultiByte(CP_UTF8, 0, value, -1, buffer, size, NULL, NULL)) ExitProcess(20);
    return buffer;
}

int wmain(int argc, wchar_t **argv) {
    if (argc != 3 && argc != 4) return 2;
    wchar_t coreclr[32768], executable[32768];
    if (swprintf_s(coreclr, 32768, L"%s\\coreclr.dll", argv[1]) < 0) return 3;
    if (!GetModuleFileNameW(NULL, executable, 32768)) return 4;
    if (argc == 4 && !LoadLibraryW(argv[3])) return 5;
    if (!SetEnvironmentVariableW(L"DOORSTOP_INVOKE_DLL_PATH", argv[2])) return 6;
    HMODULE module = LoadLibraryW(coreclr);
    if (!module) { fprintf(stderr, "CoreCLR load failed: %lu\n", GetLastError()); return 7; }
    initialize_fn initialize = (initialize_fn)(void *)GetProcAddress(module, "coreclr_initialize");
    delegate_fn create_delegate = (delegate_fn)(void *)GetProcAddress(module, "coreclr_create_delegate");
    if (!initialize || !create_delegate) return 8;
    char *target = utf8(argv[2]);
    char *separator = strrchr(target, '\\');
    if (!separator) return 9;
    *separator = 0;
    char *name = separator + 1;
    char *extension = strrchr(name, '.');
    if (!extension) return 10;
    *extension = 0;
    char *runtime = utf8(argv[1]);
    size_t size = strlen(runtime) + strlen(target) + 2;
    char *paths = malloc(size);
    if (!paths || sprintf_s(paths, size, "%s;%s", runtime, target) < 0) return 11;
    const char *keys[] = { "APP_PATHS" };
    const char *values[] = { paths };
    void *host = NULL;
    unsigned int domain = 0;
    int result = initialize(utf8(executable), "Doorstop Domain", 1, keys, values, &host, &domain);
    if (result) { fprintf(stderr, "CoreCLR initialization failed: 0x%08x\n", result); return 12; }
    void (*start)(void) = NULL;
    result = create_delegate(host, domain, name, "Doorstop.Entrypoint", "Start", (void **)&start);
    if (result || !start) { fprintf(stderr, "Entrypoint resolution failed: 0x%08x\n", result); return 13; }
    start();
    if (argc == 4) Sleep(5500);
    ExitProcess(0);
}
