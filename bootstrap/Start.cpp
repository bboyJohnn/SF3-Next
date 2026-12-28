// Native x86 entry point. The WPF executable cannot diagnose a missing CLR.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <shellapi.h>
#include <VersionHelpers.h>
#include <string>
#include "Integrity.h"

namespace {
enum class Issue { None, Windows, Package, Runtime, RuntimeDenied, RuntimeRead, Wpf, Integrity, Launch };

struct Check {
    bool windows10, x64, client;
    DWORD release;
    bool frameworkFiles;
    LSTATUS releaseStatus = ERROR_SUCCESS;
    Issue result() const {
        if (!windows10 || !x64) return Issue::Windows;
        if (!client) return Issue::Package;
        if (releaseStatus == ERROR_FILE_NOT_FOUND || releaseStatus == ERROR_PATH_NOT_FOUND) return Issue::Runtime;
        if (releaseStatus == ERROR_ACCESS_DENIED) return Issue::RuntimeDenied;
        if (releaseStatus != ERROR_SUCCESS || release > 0x7fffffffUL) return Issue::RuntimeRead;
        // Minimum release value across all Windows versions, including 1903.
        if (release < 528040) return Issue::Runtime;
        return frameworkFiles ? Issue::None : Issue::Wpf;
    }
};

// Forward only the literal modes used by the four user-facing scripts.
const wchar_t* modeFor(int argc, const wchar_t* arg) {
    if (argc == 1) return L"";
    if (argc == 2 && arg) {
        for (auto option : {L"--create", L"--join", L"--viewer", L"--offline"})
            if (wcscmp(option, arg) == 0) return option;
    }
    return nullptr;
}

bool regularFile(const std::wstring& name) {
    WIN32_FILE_ATTRIBUTE_DATA data{};
    return GetFileAttributesExW(name.c_str(), GetFileExInfoStandard, &data)
        && !(data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
        && (data.nFileSizeLow || data.nFileSizeHigh);
}

bool frameworkFilesPresent() {
    wchar_t system[MAX_PATH]{};
    const UINT length = GetSystemWindowsDirectoryW(system, MAX_PATH);
    if (!length || length >= MAX_PATH) return false;
    const auto root = std::wstring(system) + L"\\Microsoft.NET\\Framework64\\v4.0.30319\\";
    for (auto file : {L"clr.dll", L"mscorlib.dll", L"System.Xaml.dll", L"WPF\\WindowsBase.dll",
                      L"WPF\\PresentationCore.dll", L"WPF\\PresentationFramework.dll"}) {
        if (!regularFile(root + file)) return false;
    }
    return true;
}

Check inspect(const std::wstring& exe) {
    SYSTEM_INFO system{};
    GetNativeSystemInfo(&system);
    DWORD release = 0, bytes = sizeof release;
    LSTATUS status = RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v4\\Full",
            L"Release", RRF_RT_REG_DWORD | RRF_SUBKEY_WOW6464KEY, nullptr, &release, &bytes);
    if (status == ERROR_SUCCESS && bytes != sizeof release) status = ERROR_INVALID_DATA;
    return {IsWindows10OrGreater() != FALSE, system.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_AMD64,
            regularFile(exe), release, frameworkFilesPresent(), status};
}

struct Help {
    const wchar_t* title;
    const wchar_t* details;
    const wchar_t* action;
    const wchar_t* url;
};

Help message(Issue issue, bool ru) {
    constexpr auto releases = L"https://github.com/bboyJohnn/SF3-Next/releases/latest";
    switch (issue) {
    case Issue::Windows:
        return {ru ? L"Нужна 64-разрядная Windows 10 или 11" : L"Windows 10 or 11 with x64 support is required",
                ru ? L"На этом компьютере не обнаружена поддерживаемая система. Проверьте версию и разрядность Windows."
                   : L"Check the Windows version and system type on this PC before running SF3 Next.",
                ru ? L"Требования Windows 11" : L"Windows 11 requirements",
                L"https://www.microsoft.com/windows/windows-11-specifications"};
    case Issue::Package:
        return {ru ? L"Не найден system\\client.exe" : L"system\\client.exe is missing",
                ru ? L"Распакуйте ZIP целиком. Оставьте папку system рядом с SF3-Next.exe."
                   : L"Extract the complete ZIP. Keep the system folder next to SF3-Next.exe.",
                ru ? L"Скачать клиент с GitHub" : L"Get the client from GitHub", releases};
    case Issue::Runtime:
        return {ru ? L"Нужен .NET Framework 4.8 или новее" : L".NET Framework 4.8 or later is required",
                ru ? L"Установите .NET Framework 4.8 Runtime с сайта Microsoft. Если установщик попросит, перезагрузите компьютер и снова откройте SF3-Next.exe."
                   : L"Install the .NET Framework 4.8 Runtime from Microsoft. If prompted, restart your PC and run SF3-Next.exe again.",
                ru ? L"Скачать Runtime с сайта Microsoft" : L"Get the Runtime from Microsoft",
                L"https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48"};
    case Issue::RuntimeDenied:
    case Issue::RuntimeRead:
        return {ru ? L"Не удалось проверить версию .NET Framework" : L"Could not verify the .NET Framework version",
                issue == Issue::RuntimeDenied
                    ? (ru ? L"Windows отказала в доступе к сведениям о версии .NET Framework в реестре."
                          : L"Windows denied access to the .NET Framework version in the registry.")
                    : (ru ? L"Не удалось прочитать значение Release в реестре. Повторите проверку."
                          : L"Could not read the Release value in the registry. Check again."),
                ru ? L"Как проверить версию .NET Framework" : L"How to check the .NET Framework version",
                L"https://learn.microsoft.com/dotnet/framework/install/how-to-determine-which-versions-are-installed"};
    case Issue::Wpf:
        return {ru ? L"Недоступны компоненты .NET Framework" : L".NET Framework components are unavailable",
                ru ? L"Не найдены системные файлы .NET Framework или WPF. Восстановите .NET Framework и повторите проверку."
                   : L"Some .NET Framework or WPF files are missing. Repair .NET Framework and check again.",
                ru ? L"Восстановление .NET Framework" : L"Repair .NET Framework",
                L"https://learn.microsoft.com/dotnet/framework/install/repair"};
    case Issue::Integrity:
        return {ru ? L"Целостность клиента не подтверждена" : L"Client integrity check failed",
                ru ? L"Не удалось проверить system\\client.exe. Запуск остановлен. Убедитесь, что файлы относятся к одной проверенной версии."
                   : L"Could not verify system\\client.exe. Startup stopped. Use files from the same verified release.",
                ru ? L"Сведения о выпусках" : L"Release information", releases};
    case Issue::Launch:
        return {ru ? L"Windows не смогла открыть system\\client.exe" : L"Windows could not open system\\client.exe",
                ru ? L"Проверьте доступ к файлу. Если архив повреждён, распакуйте клиент заново в отдельную папку."
                   : L"Check file access. If the ZIP is damaged, extract a fresh copy into a new folder.",
                ru ? L"Скачать клиент с GitHub" : L"Get the client from GitHub", releases};
    default:
        return {};
    }
}

bool retry(Issue issue, DWORD error, bool ru) {
    const auto m = message(issue, ru);
    std::wstring body = m.details;
    if (error) body += (ru ? L"\n\nКод ошибки Windows " : L"\n\nWindows error ") + std::to_wstring(error);
    body += L"\n\n";
    body += m.url;
    constexpr int open = 101;
    const TASKDIALOG_BUTTON actions[] = {{open, m.action},
        {IDRETRY, ru ? L"Проверить ещё раз" : L"Check again"}};
    TASKDIALOGCONFIG dialog{};
    dialog.cbSize = sizeof dialog;
    dialog.dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | TDF_USE_COMMAND_LINKS | TDF_SIZE_TO_CONTENT;
    dialog.pszWindowTitle = L"SF3 Next";
    dialog.pszMainIcon = TD_WARNING_ICON;
    dialog.pszMainInstruction = m.title;
    dialog.pszContent = body.c_str();
    dialog.dwCommonButtons = TDCBF_CLOSE_BUTTON;
    dialog.cButtons = ARRAYSIZE(actions);
    dialog.pButtons = actions;
    dialog.nDefaultButton = IDRETRY;
    for (;;) {
        int response = 0;
        if (FAILED(TaskDialogIndirect(&dialog, &response, nullptr, nullptr))) {
            const auto fallback = std::wstring(m.title) + L"\n\n" + body;
            return MessageBoxW(nullptr, fallback.c_str(), L"SF3 Next", MB_ICONWARNING | MB_RETRYCANCEL) == IDRETRY;
        }
        if (response != open) return response == IDRETRY;
        // No redirects supplied by arguments, registry values, or package contents.
        if (reinterpret_cast<INT_PTR>(ShellExecuteW(nullptr, L"open", m.url, nullptr, nullptr, SW_SHOWNORMAL)) <= 32)
            MessageBoxW(nullptr, m.url, ru ? L"Откройте ссылку в браузере" : L"Open this address in your browser", MB_ICONINFORMATION);
    }
}
} // namespace

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    int argc = 0;
    auto argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (!argv) return 2;
    const auto mode = modeFor(argc, argc == 2 ? argv[1] : nullptr);
    LocalFree(argv);
    if (!mode) return 2;
    const bool ru = PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_RUSSIAN;
    std::wstring self(32768, L'\0');
    const DWORD length = GetModuleFileNameW(nullptr, self.data(), static_cast<DWORD>(self.size()));
    if (!length || length >= self.size() || self.rfind(L'\\') == std::wstring::npos) {
        MessageBoxW(nullptr, ru ? L"Не удалось определить папку клиента." : L"Could not locate the client folder.",
                    L"SF3 Next", MB_ICONERROR);
        return 1;
    }
    const auto dir = self.substr(0, self.rfind(L'\\') + 1);
    const auto exe = dir + L"system\\client.exe";
    for (;;) {
        auto issue = inspect(exe).result();
        DWORD error = 0;
        {
            integrity::Client checked;
            if (issue == Issue::None && !checked.verify(dir, integrity::expectedClient())) issue = Issue::Integrity;
            if (issue == Issue::None) {
                STARTUPINFOW start{};
                start.cb = sizeof start;
                PROCESS_INFORMATION process{};
                auto args = L"\"" + exe + L"\"";
                if (*mode) args += std::wstring(L" ") + mode;
                if (CreateProcessW(exe.c_str(), args.data(), nullptr, nullptr, FALSE, 0, nullptr,
                                   dir.c_str(), &start, &process)) {
                    CloseHandle(process.hThread);
                    CloseHandle(process.hProcess);
                    return 0;
                }
                error = GetLastError();
                issue = Issue::Launch;
            }
        }
        if (!retry(issue, error, ru)) return 1;
    }
}
