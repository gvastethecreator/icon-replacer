#include <windows.h>
#include <shlobj_core.h>
#include <shobjidl_core.h>
#include <wrl/client.h>

#include <chrono>
#include <iostream>
#include <string>

using Microsoft::WRL::ComPtr;

namespace
{
constexpr GUID CLSID_ChangeIcon =
{
    0xb8f1a86d,
    0x4c52,
    0x4c53,
    { 0xbf, 0x72, 0x30, 0xb5, 0x9f, 0x7f, 0x0f, 0x7d }
};

constexpr GUID CLSID_ClassicContextMenu =
{
    0xb8f1a86d,
    0x4c52,
    0x4c53,
    { 0xbf, 0x72, 0x30, 0xb5, 0x9f, 0x7f, 0x0f, 0x7f }
};

constexpr auto ClassicQueryBudget = std::chrono::milliseconds(250);

using DllGetClassObjectFunction = HRESULT(__stdcall*)(REFCLSID, REFIID, void**);

int Fail(const wchar_t* message, HRESULT result = E_FAIL)
{
    std::wcerr << L"FAIL: " << message << L" (0x" << std::hex << result << L")\n";
    return 1;
}

HRESULT CreateCommand(
    DllGetClassObjectFunction getClassObject,
    const GUID& classId,
    IExplorerCommand** command)
{
    *command = nullptr;
    IClassFactory* factory = nullptr;
    auto result = getClassObject(classId, IID_PPV_ARGS(&factory));
    if (FAILED(result))
    {
        return result;
    }

    result = factory->CreateInstance(nullptr, IID_PPV_ARGS(command));
    factory->Release();
    return result;
}

HRESULT ReadTitle(IExplorerCommand* command, std::wstring& title)
{
    PWSTR value = nullptr;
    const auto result = command->GetTitle(nullptr, &value);
    if (SUCCEEDED(result) && value != nullptr)
    {
        title = value;
    }

    CoTaskMemFree(value);
    return result;
}

HRESULT ReadIcon(IExplorerCommand* command, std::wstring& icon)
{
    PWSTR value = nullptr;
    const auto result = command->GetIcon(nullptr, &value);
    if (SUCCEEDED(result) && value != nullptr)
    {
        icon = value;
    }

    CoTaskMemFree(value);
    return result;
}

HRESULT VerifyClassicInvocationIsSuppressed(
    DllGetClassObjectFunction getClassObject,
    const GUID& classId,
    IShellItemArray* items)
{
    IExplorerCommand* command = nullptr;
    auto result = CreateCommand(getClassObject, classId, &command);
    if (FAILED(result))
    {
        return result;
    }

    EXPCMDSTATE state = ECS_DISABLED;
    result = command->GetState(items, FALSE, &state);
    if (FAILED(result) || state != ECS_ENABLED)
    {
        command->Release();
        return E_UNEXPECTED;
    }

    IObjectWithSelection* selectionAware = nullptr;
    result = command->QueryInterface(IID_PPV_ARGS(&selectionAware));
    if (SUCCEEDED(result))
    {
        result = selectionAware->SetSelection(items);
        selectionAware->Release();
    }

    state = ECS_ENABLED;
    if (SUCCEEDED(result))
    {
        result = command->GetState(items, FALSE, &state);
    }

    command->Release();
    return SUCCEEDED(result) && state == ECS_HIDDEN ? S_OK : E_UNEXPECTED;
}

HRESULT CreateSelectionDataObject(const std::wstring& path, IDataObject** dataObject)
{
    *dataObject = nullptr;
    PIDLIST_ABSOLUTE absoluteItem = nullptr;
    auto result = SHParseDisplayName(path.c_str(), nullptr, &absoluteItem, 0, nullptr);
    if (FAILED(result))
    {
        return result;
    }

    const auto parent = ILCloneFull(absoluteItem);
    if (parent == nullptr)
    {
        ILFree(absoluteItem);
        return E_OUTOFMEMORY;
    }

    const PCUITEMID_CHILD child = ILFindLastID(absoluteItem);
    if (!ILRemoveLastID(parent))
    {
        ILFree(parent);
        ILFree(absoluteItem);
        return HRESULT_FROM_WIN32(ERROR_BAD_PATHNAME);
    }

    LPCITEMIDLIST children[] = { child };
    result = SHCreateDataObject(
        parent,
        1,
        children,
        nullptr,
        IID_PPV_ARGS(dataObject));
    ILFree(parent);
    ILFree(absoluteItem);
    return result;
}

bool ReadMenuItem(HMENU menu, UINT position, MENUITEMINFOW& item, std::wstring& title)
{
    wchar_t buffer[256]{};
    item = {};
    item.cbSize = sizeof(item);
    item.fMask = MIIM_FTYPE | MIIM_STRING | MIIM_BITMAP | MIIM_SUBMENU | MIIM_ID;
    item.dwTypeData = buffer;
    item.cch = static_cast<UINT>(std::size(buffer));
    if (!GetMenuItemInfoW(menu, position, TRUE, &item))
    {
        return false;
    }

    title = buffer;
    return true;
}

bool IsRenderableMenuBitmap(HBITMAP bitmap)
{
    BITMAP details{};
    if (bitmap == nullptr ||
        GetObjectW(bitmap, sizeof(details), &details) != sizeof(details) ||
        details.bmWidth <= 0 || details.bmHeight <= 0 ||
        details.bmBitsPixel != 32 || details.bmBits == nullptr)
    {
        return false;
    }

    const auto pixelCount = static_cast<size_t>(details.bmWidth) * details.bmHeight;
    const auto* pixels = static_cast<const DWORD*>(details.bmBits);
    for (size_t index = 0; index < pixelCount; ++index)
    {
        if ((pixels[index] & 0xff000000) != 0)
        {
            return true;
        }
    }

    return false;
}

HRESULT CreateSmokeShortcut(
    const std::wstring& targetPath,
    std::wstring& shortcutPath,
    std::wstring& smokeDirectory)
{
    wchar_t temporaryPath[MAX_PATH]{};
    const auto length = GetTempPathW(static_cast<DWORD>(std::size(temporaryPath)), temporaryPath);
    if (length == 0 || length >= std::size(temporaryPath))
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    smokeDirectory = std::wstring(temporaryPath) + L"IconReplacer.ShellExtension.Smoke";
    if (!CreateDirectoryW(smokeDirectory.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS)
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    shortcutPath = smokeDirectory + L"\\ClassicTarget.lnk";
    DeleteFileW(shortcutPath.c_str());

    IShellLinkW* shortcut = nullptr;
    auto result = CoCreateInstance(
        CLSID_ShellLink,
        nullptr,
        CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(&shortcut));
    if (FAILED(result))
    {
        return result;
    }

    result = shortcut->SetPath(targetPath.c_str());
    IPersistFile* persistFile = nullptr;
    if (SUCCEEDED(result))
    {
        result = shortcut->QueryInterface(IID_PPV_ARGS(&persistFile));
    }
    if (SUCCEEDED(result))
    {
        result = persistFile->Save(shortcutPath.c_str(), TRUE);
    }

    if (persistFile != nullptr)
    {
        persistFile->Release();
    }
    shortcut->Release();
    return result;
}

/// Points the extension at preferences of our own, so the test never reads the real ones.
bool WriteLanguage(const std::wstring& appData, const char* language)
{
    const auto folder = appData + L"\\Icon Replacer";
    CreateDirectoryW(folder.c_str(), nullptr);
    const auto file = CreateFileW(
        (folder + L"\\preferences.json").c_str(),
        GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
    {
        return false;
    }

    const auto text = std::string("{\r\n  \"Theme\": \"Dark\",\r\n  \"Language\": \"") + language + "\"\r\n}";
    DWORD written = 0;
    const auto succeeded = WriteFile(file, text.data(), static_cast<DWORD>(text.size()), &written, nullptr);
    CloseHandle(file);
    return succeeded && written == text.size();
}

HRESULT ReadState(
    DllGetClassObjectFunction getClassObject, IShellItemArray* items, EXPCMDSTATE& state)
{
    ComPtr<IExplorerCommand> command;
    const auto result = CreateCommand(getClassObject, CLSID_ChangeIcon, &command);
    return FAILED(result) ? result : command->GetState(items, FALSE, &state);
}

/// Checks both menus for one selected item.
int CheckSelection(
    DllGetClassObjectFunction getClassObject, const std::wstring& path, const wchar_t* expectedTitle)
{
    ComPtr<IDataObject> selection;
    ComPtr<IShellItemArray> items;
    auto result = CreateSelectionDataObject(path, &selection);
    if (SUCCEEDED(result))
    {
        result = SHCreateShellItemArrayFromDataObject(selection.Get(), IID_PPV_ARGS(&items));
    }
    if (FAILED(result))
    {
        return Fail(L"Selection could not be created", result);
    }

    result = VerifyClassicInvocationIsSuppressed(getClassObject, CLSID_ChangeIcon, items.Get());
    if (FAILED(result))
    {
        return Fail(L"The command appears twice in the classic menu", result);
    }

    ComPtr<IClassFactory> factory;
    ComPtr<IShellExtInit> initializer;
    ComPtr<IContextMenu> contextMenu;
    result = getClassObject(CLSID_ClassicContextMenu, IID_PPV_ARGS(&factory));
    if (SUCCEEDED(result))
    {
        result = factory->CreateInstance(nullptr, IID_PPV_ARGS(&initializer));
    }
    if (SUCCEEDED(result))
    {
        result = initializer.As(&contextMenu);
    }
    if (SUCCEEDED(result))
    {
        result = initializer->Initialize(nullptr, selection.Get(), nullptr);
    }
    if (FAILED(result))
    {
        return Fail(L"Classic handler could not take the selection", result);
    }

    const auto menu = CreatePopupMenu();
    const auto started = std::chrono::steady_clock::now();
    result = contextMenu->QueryContextMenu(menu, 0, 4000, 4000, CMF_NORMAL);
    const auto duration = std::chrono::steady_clock::now() - started;
    MENUITEMINFOW separator{};
    MENUITEMINFOW entry{};
    std::wstring separatorTitle;
    std::wstring title;
    const auto valid = SUCCEEDED(result) && LOWORD(result) == 1 &&
        GetMenuItemCount(menu) == 2 &&
        ReadMenuItem(menu, 0, separator, separatorTitle) && (separator.fType & MFT_SEPARATOR) != 0 &&
        ReadMenuItem(menu, 1, entry, title) && title == expectedTitle &&
        entry.wID == 4000 && entry.hSubMenu == nullptr && IsRenderableMenuBitmap(entry.hbmpItem);
    DestroyMenu(menu);
    if (!valid)
    {
        return Fail(L"Classic menu must have one entry with its icon", result);
    }

    return duration <= ClassicQueryBudget ? 0 : Fail(L"Classic menu took too long");
}

int Run(DllGetClassObjectFunction getClassObject, const std::wstring& root)
{
    const auto folder = root + L"\\Folder";
    CreateDirectoryW(folder.c_str(), nullptr);
    SetEnvironmentVariableW(L"APPDATA", root.c_str());

    std::wstring shortcut;
    std::wstring shortcutDirectory;
    auto result = CreateSmokeShortcut(folder, shortcut, shortcutDirectory);
    if (FAILED(result))
    {
        return Fail(L"Shortcut could not be created", result);
    }

    struct Language { const char* code; const wchar_t* title; };
    for (const auto& language : { Language{ "es", L"Cambiar icono" }, Language{ "en", L"Change icon" } })
    {
        ComPtr<IExplorerCommand> command;
        std::wstring title;
        std::wstring icon;
        EXPCMDFLAGS flags{};
        if (!WriteLanguage(root, language.code) ||
            FAILED(CreateCommand(getClassObject, CLSID_ChangeIcon, &command)) ||
            FAILED(ReadTitle(command.Get(), title)) || title != language.title ||
            FAILED(ReadIcon(command.Get(), icon)) ||
            GetFileAttributesW(icon.c_str()) == INVALID_FILE_ATTRIBUTES ||
            FAILED(command->GetFlags(&flags)) || flags != ECF_DEFAULT)
        {
            return Fail(L"The command has the wrong title, icon or flags");
        }

        if (CheckSelection(getClassObject, folder, language.title) != 0 ||
            CheckSelection(getClassObject, shortcut, language.title) != 0)
        {
            return 1;
        }
    }

    // Two folders are one selection. A file among them hides the entry.
    PIDLIST_ABSOLUTE ids[2]{};
    const auto file = root + L"\\Icon Replacer\\preferences.json";
    const std::wstring second[] = { shortcut, file };
    const EXPCMDSTATE expected[] = { ECS_ENABLED, ECS_HIDDEN };
    for (int index = 0; index < 2; ++index)
    {
        ComPtr<IShellItemArray> items;
        EXPCMDSTATE state = ECS_DISABLED;
        result = SHParseDisplayName(folder.c_str(), nullptr, &ids[0], 0, nullptr);
        if (SUCCEEDED(result))
        {
            result = SHParseDisplayName(second[index].c_str(), nullptr, &ids[1], 0, nullptr);
        }
        if (SUCCEEDED(result))
        {
            result = SHCreateShellItemArrayFromIDLists(
                2, const_cast<PCIDLIST_ABSOLUTE_ARRAY>(ids), &items);
        }
        if (SUCCEEDED(result))
        {
            result = ReadState(getClassObject, items.Get(), state);
        }
        ILFree(ids[0]);
        ILFree(ids[1]);
        if (FAILED(result) || state != expected[index])
        {
            return Fail(L"A selection of several items has the wrong state", result);
        }
    }

    return 0;
}
}

int wmain(int argumentCount, wchar_t** arguments)
{
    if (argumentCount != 2)
    {
        return Fail(L"Usage: ShellExtensionSmoke <IconReplacer.ShellExtension.dll>");
    }

    const auto coInitializeResult = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(coInitializeResult))
    {
        return Fail(L"COM could not be initialized", coInitializeResult);
    }

    const auto library = LoadLibraryW(arguments[1]);
    const auto getClassObject = library == nullptr ? nullptr :
        reinterpret_cast<DllGetClassObjectFunction>(GetProcAddress(library, "DllGetClassObject"));
    if (getClassObject == nullptr)
    {
        return Fail(L"Could not load the shell extension", HRESULT_FROM_WIN32(GetLastError()));
    }

    wchar_t temporaryPath[MAX_PATH]{};
    GetTempPathW(static_cast<DWORD>(std::size(temporaryPath)), temporaryPath);
    const auto root = std::wstring(temporaryPath) + L"IconReplacer.Smoke." +
        std::to_wstring(GetCurrentProcessId());
    CreateDirectoryW(root.c_str(), nullptr);

    const auto exitCode = Run(getClassObject, root);

    DeleteFileW((std::wstring(temporaryPath) + L"IconReplacer.ShellExtension.Smoke\\ClassicTarget.lnk").c_str());
    RemoveDirectoryW((std::wstring(temporaryPath) + L"IconReplacer.ShellExtension.Smoke").c_str());
    DeleteFileW((root + L"\\Icon Replacer\\preferences.json").c_str());
    RemoveDirectoryW((root + L"\\Icon Replacer").c_str());
    RemoveDirectoryW((root + L"\\Folder").c_str());
    RemoveDirectoryW(root.c_str());
    if (exitCode == 0)
    {
        std::wcout << L"PASS: one entry for folders, shortcuts and several items, in English and Spanish\n";
    }
    return exitCode;
}
