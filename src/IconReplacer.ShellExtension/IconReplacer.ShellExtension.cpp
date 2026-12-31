#include <windows.h>
#include <appmodel.h>
#include <knownfolders.h>
#include <shellapi.h>
#include <shlobj_core.h>
#include <shobjidl_core.h>
#include <wincodec.h>
#include <wrl/client.h>

#include <algorithm>
#include <cstring>
#include <cwctype>
#include <new>
#include <string>
#include <utility>
#include <vector>

#ifndef RETURN_IF_FAILED
#define RETURN_IF_FAILED(expression) \
    do \
    { \
        const HRESULT returnIfFailedResult = (expression); \
        if (FAILED(returnIfFailedResult)) \
        { \
            return returnIfFailedResult; \
        } \
    } while (false)
#endif

namespace
{
constexpr wchar_t AppId[] = L"!IconReplacer.App";
constexpr wchar_t PreferencesFile[] = L"%APPDATA%\\Icon Replacer\\preferences.json";
// Enough for any deliberate selection, and far below the command line limit for ordinary paths.
constexpr DWORD MaxTargets = 64;
constexpr size_t MaxCommandLine = 32000;

// Keep in sync with ShellManifestContractService.
constexpr GUID CLSID_IconReplacerChangeIconCommand =
{
    0xb8f1a86d,
    0x4c52,
    0x4c53,
    { 0xbf, 0x72, 0x30, 0xb5, 0x9f, 0x7f, 0x0f, 0x7d }
};

constexpr GUID CLSID_IconReplacerClassicContextMenu =
{
    0xb8f1a86d,
    0x4c52,
    0x4c53,
    { 0xbf, 0x72, 0x30, 0xb5, 0x9f, 0x7f, 0x0f, 0x7f }
};

HINSTANCE g_instance = nullptr;
long g_objectCount = 0;
long g_lockCount = 0;

enum class TargetKind
{
    Unknown,
    Folder,
    Shortcut
};

enum class ClassKind
{
    ChangeIconCommand,
    ClassicContextMenu
};

struct ShellTarget
{
    std::wstring path;
    TargetKind kind = TargetKind::Unknown;
};

void IncrementObjectCount()
{
    InterlockedIncrement(&g_objectCount);
}

void DecrementObjectCount()
{
    InterlockedDecrement(&g_objectCount);
}

HRESULT CopyCoTaskMemString(const wchar_t* value, PWSTR* output)
{
    if (output == nullptr)
    {
        return E_POINTER;
    }

    *output = nullptr;
    if (value == nullptr)
    {
        return E_INVALIDARG;
    }

    const auto characterCount = wcslen(value) + 1;
    const auto byteCount = characterCount * sizeof(wchar_t);
    auto* buffer = static_cast<PWSTR>(CoTaskMemAlloc(byteCount));
    if (buffer == nullptr)
    {
        return E_OUTOFMEMORY;
    }

    memcpy(buffer, value, byteCount);
    *output = buffer;
    return S_OK;
}

std::wstring ToLowerInvariant(std::wstring value)
{
    std::transform(value.begin(), value.end(), value.begin(), [](wchar_t character)
    {
        return static_cast<wchar_t>(std::towlower(character));
    });
    return value;
}

bool IsUncPath(const std::wstring& path)
{
    return path.size() >= 2 && path[0] == L'\\' && path[1] == L'\\';
}

bool EndsWithShortcutExtension(const std::wstring& path)
{
    const auto lastSlash = path.find_last_of(L"\\/");
    const auto lastDot = path.find_last_of(L'.');
    if (lastDot == std::wstring::npos || (lastSlash != std::wstring::npos && lastDot < lastSlash))
    {
        return false;
    }

    return ToLowerInvariant(path.substr(lastDot)) == L".lnk";
}

std::wstring CombinePath(const std::wstring& directory, const std::wstring& name)
{
    if (directory.empty() || directory.back() == L'\\')
    {
        return directory + name;
    }

    return directory + L"\\" + name;
}

TargetKind ResolveTargetKind(const std::wstring& path)
{
    if (path.empty() || IsUncPath(path))
    {
        return TargetKind::Unknown;
    }

    const auto attributes = GetFileAttributesW(path.c_str());
    if (attributes == INVALID_FILE_ATTRIBUTES)
    {
        return TargetKind::Unknown;
    }

    if ((attributes & FILE_ATTRIBUTE_DIRECTORY) == FILE_ATTRIBUTE_DIRECTORY)
    {
        return TargetKind::Folder;
    }

    return EndsWithShortcutExtension(path) ? TargetKind::Shortcut : TargetKind::Unknown;
}

HRESULT TryGetTargets(IShellItemArray* items, std::vector<ShellTarget>& targets)
{
    targets.clear();
    if (items == nullptr)
    {
        return E_INVALIDARG;
    }

    DWORD count = 0;
    RETURN_IF_FAILED(items->GetCount(&count));
    if (count == 0 || count > MaxTargets)
    {
        return HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED);
    }

    for (DWORD index = 0; index < count; ++index)
    {
        Microsoft::WRL::ComPtr<IShellItem> item;
        RETURN_IF_FAILED(items->GetItemAt(index, &item));
        PWSTR path = nullptr;
        RETURN_IF_FAILED(item->GetDisplayName(SIGDN_FILESYSPATH, &path));
        ShellTarget target{ path, ResolveTargetKind(path) };
        CoTaskMemFree(path);
        if (target.kind == TargetKind::Unknown)
        {
            targets.clear();
            return HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED);
        }

        targets.push_back(std::move(target));
    }

    return S_OK;
}

std::wstring QuoteArgument(const std::wstring& argument)
{
    // A backslash before the closing quote would escape it, as in "D:\".
    const auto last = argument.find_last_not_of(L'\\');
    const auto trailing = argument.size() - (last == std::wstring::npos ? 0 : last + 1);
    return L"\"" + argument + std::wstring(trailing, L'\\') + L"\"";
}

std::wstring BuildArguments(const std::vector<ShellTarget>& targets)
{
    std::wstring arguments = L"change-icon";
    POINT pointer{};
    if (GetCursorPos(&pointer))
    {
        arguments += L" --at " + std::to_wstring(pointer.x) + L"," + std::to_wstring(pointer.y);
    }

    for (const auto& target : targets)
    {
        arguments += L" --target " + QuoteArgument(target.path) + L" --target-kind " +
            (target.kind == TargetKind::Folder ? L"folder" : L"shortcut");
    }

    return arguments;
}

/// The language chosen in the app, or the one Windows uses until there is a choice.
bool UseSpanish()
{
    wchar_t path[MAX_PATH]{};
    const auto length = ExpandEnvironmentStringsW(PreferencesFile, path, ARRAYSIZE(path));
    if (length > 0 && length <= ARRAYSIZE(path))
    {
        const auto file = CreateFileW(
            path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file != INVALID_HANDLE_VALUE)
        {
            char buffer[2048]{};
            DWORD read = 0;
            const auto succeeded = ReadFile(file, buffer, sizeof(buffer) - 1, &read, nullptr);
            CloseHandle(file);
            const std::string text(buffer, succeeded ? read : 0);
            const auto key = text.find("\"Language\"");
            const auto value = key == std::string::npos ? key : text.find_first_not_of(" \t:", key + 10);
            if (value != std::string::npos)
            {
                if (text.compare(value, 4, "\"es\"") == 0)
                {
                    return true;
                }
                if (text.compare(value, 4, "\"en\"") == 0)
                {
                    return false;
                }
            }
        }
    }

    return PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_SPANISH;
}

const wchar_t* Title()
{
    return UseSpanish() ? L"Cambiar icono" : L"Change icon";
}

HRESULT GetModuleDirectory(std::wstring& directory)
{
    std::vector<wchar_t> buffer(32768);
    const auto length = GetModuleFileNameW(g_instance, buffer.data(), static_cast<DWORD>(buffer.size()));
    if (length == 0 || length >= buffer.size())
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    directory.assign(buffer.data(), length);
    const auto slash = directory.find_last_of(L"\\/");
    if (slash == std::wstring::npos)
    {
        return HRESULT_FROM_WIN32(ERROR_BAD_PATHNAME);
    }

    directory.resize(slash);
    return S_OK;
}

std::wstring GetApplicationIconPath()
{
    std::wstring directory;
    if (FAILED(GetModuleDirectory(directory)))
    {
        return {};
    }

    const auto assetsDirectory = CombinePath(directory, L"Assets");
    const auto iconPath = CombinePath(assetsDirectory, L"AppIcon.ico");
    return GetFileAttributesW(iconPath.c_str()) == INVALID_FILE_ATTRIBUTES
        ? std::wstring{}
        : iconPath;
}

HBITMAP CreateMenuBitmapForIconFile(
    IWICImagingFactory* imagingFactory,
    const std::wstring& iconPath)
{
    if (imagingFactory == nullptr || iconPath.empty())
    {
        return nullptr;
    }

    using Microsoft::WRL::ComPtr;

    ComPtr<IWICBitmapDecoder> decoder;
    if (FAILED(imagingFactory->CreateDecoderFromFilename(
        iconPath.c_str(),
        nullptr,
        GENERIC_READ,
        WICDecodeMetadataCacheOnLoad,
        &decoder)))
    {
        return nullptr;
    }

    const auto targetWidth = static_cast<UINT>(GetSystemMetrics(SM_CXSMICON));
    const auto targetHeight = static_cast<UINT>(GetSystemMetrics(SM_CYSMICON));
    UINT frameCount = 0;
    if (targetWidth == 0 || targetHeight == 0 ||
        FAILED(decoder->GetFrameCount(&frameCount)) || frameCount == 0)
    {
        return nullptr;
    }

    ComPtr<IWICBitmapFrameDecode> selectedFrame;
    bool selectedFrameMeetsTarget = false;
    ULONGLONG selectedArea = 0;
    for (UINT index = 0; index < frameCount; ++index)
    {
        ComPtr<IWICBitmapFrameDecode> frame;
        UINT width = 0;
        UINT height = 0;
        if (FAILED(decoder->GetFrame(index, &frame)) ||
            FAILED(frame->GetSize(&width, &height)) || width == 0 || height == 0)
        {
            continue;
        }

        const auto meetsTarget = width >= targetWidth && height >= targetHeight;
        const auto area = static_cast<ULONGLONG>(width) * height;
        const auto isBetter = selectedFrame == nullptr ||
            (meetsTarget && !selectedFrameMeetsTarget) ||
            (meetsTarget == selectedFrameMeetsTarget &&
                ((meetsTarget && area < selectedArea) || (!meetsTarget && area > selectedArea)));
        if (isBetter)
        {
            selectedFrame = frame;
            selectedFrameMeetsTarget = meetsTarget;
            selectedArea = area;
        }
    }

    if (selectedFrame == nullptr)
    {
        return nullptr;
    }

    ComPtr<IWICBitmapScaler> scaler;
    if (FAILED(imagingFactory->CreateBitmapScaler(&scaler)) ||
        FAILED(scaler->Initialize(
            selectedFrame.Get(),
            targetWidth,
            targetHeight,
            WICBitmapInterpolationModeFant)))
    {
        return nullptr;
    }

    ComPtr<IWICFormatConverter> converter;
    if (FAILED(imagingFactory->CreateFormatConverter(&converter)) ||
        FAILED(converter->Initialize(
            scaler.Get(),
            GUID_WICPixelFormat32bppPBGRA,
            WICBitmapDitherTypeNone,
            nullptr,
            0,
            WICBitmapPaletteTypeCustom)))
    {
        return nullptr;
    }

    BITMAPINFO bitmapInfo{};
    bitmapInfo.bmiHeader.biSize = sizeof(bitmapInfo.bmiHeader);
    bitmapInfo.bmiHeader.biWidth = static_cast<LONG>(targetWidth);
    bitmapInfo.bmiHeader.biHeight = -static_cast<LONG>(targetHeight);
    bitmapInfo.bmiHeader.biPlanes = 1;
    bitmapInfo.bmiHeader.biBitCount = 32;
    bitmapInfo.bmiHeader.biCompression = BI_RGB;

    void* pixels = nullptr;
    const auto screen = GetDC(nullptr);
    const auto bitmap = CreateDIBSection(
        screen,
        &bitmapInfo,
        DIB_RGB_COLORS,
        &pixels,
        nullptr,
        0);
    if (screen != nullptr)
    {
        ReleaseDC(nullptr, screen);
    }

    if (bitmap == nullptr || pixels == nullptr)
    {
        if (bitmap != nullptr)
        {
            DeleteObject(bitmap);
        }
        return nullptr;
    }

    const auto stride = targetWidth * 4;
    const auto bufferSize = stride * targetHeight;
    if (FAILED(converter->CopyPixels(nullptr, stride, bufferSize, static_cast<BYTE*>(pixels))))
    {
        DeleteObject(bitmap);
        return nullptr;
    }

    return bitmap;
}

/// Starts the app by its package identity, which it needs to find the Windows App SDK.
/// Explorer loads this extension in a host process of the same package.
HRESULT LaunchApp(const std::vector<ShellTarget>& targets)
{
    if (targets.empty())
    {
        return E_INVALIDARG;
    }

    const auto arguments = BuildArguments(targets);
    if (arguments.size() > MaxCommandLine)
    {
        return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
    }

    wchar_t family[PACKAGE_FAMILY_NAME_MAX_LENGTH + 1]{};
    UINT32 length = ARRAYSIZE(family);
    RETURN_IF_FAILED(HRESULT_FROM_WIN32(GetCurrentPackageFamilyName(&length, family)));

    Microsoft::WRL::ComPtr<IApplicationActivationManager> manager;
    RETURN_IF_FAILED(CoCreateInstance(
        CLSID_ApplicationActivationManager, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&manager)));
    // The panel opens in front, where the menu was.
    CoAllowSetForegroundWindow(manager.Get(), nullptr);
    DWORD processId = 0;
    return manager->ActivateApplication(
        (std::wstring(family) + AppId).c_str(), arguments.c_str(), AO_NONE, &processId);
}

class ExplorerCommand final : public IExplorerCommand, public IObjectWithSelection
{
public:
    ExplorerCommand()
    {
        IncrementObjectCount();
    }

    ~ExplorerCommand()
    {
        if (selection_ != nullptr)
        {
            selection_->Release();
        }

        DecrementObjectCount();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** object) override
    {
        if (object == nullptr)
        {
            return E_POINTER;
        }

        *object = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IExplorerCommand))
        {
            *object = static_cast<IExplorerCommand*>(this);
        }
        else if (IsEqualIID(riid, IID_IObjectWithSelection))
        {
            *object = static_cast<IObjectWithSelection*>(this);
        }
        else
        {
            return E_NOINTERFACE;
        }

        AddRef();
        return S_OK;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&referenceCount_));
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        const auto count = InterlockedDecrement(&referenceCount_);
        if (count == 0)
        {
            delete this;
        }

        return static_cast<ULONG>(count);
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override
    {
        return CopyCoTaskMemString(Title(), name);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        if (icon == nullptr)
        {
            return E_POINTER;
        }

        *icon = nullptr;
        const auto applicationIcon = GetApplicationIconPath();
        return applicationIcon.empty()
            ? E_NOTIMPL
            : CopyCoTaskMemString(applicationIcon.c_str(), icon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tooltip) override
    {
        if (tooltip != nullptr)
        {
            *tooltip = nullptr;
        }

        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetCanonicalName(GUID* commandName) override
    {
        if (commandName == nullptr)
        {
            return E_POINTER;
        }

        *commandName = CLSID_IconReplacerChangeIconCommand;
        return S_OK;
    }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        if (state == nullptr)
        {
            return E_POINTER;
        }

        if (classicInvocation_)
        {
            *state = ECS_HIDDEN;
            return S_OK;
        }

        std::vector<ShellTarget> targets;
        *state = SUCCEEDED(TryGetTargets(items, targets)) ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP SetSelection(IShellItemArray* items) override
    {
        if (selection_ != nullptr)
        {
            selection_->Release();
        }

        selection_ = items;
        classicInvocation_ = selection_ != nullptr;
        if (selection_ != nullptr)
        {
            selection_->AddRef();
        }

        return S_OK;
    }

    IFACEMETHODIMP GetSelection(REFIID riid, void** object) override
    {
        if (object == nullptr)
        {
            return E_POINTER;
        }

        *object = nullptr;
        return selection_ == nullptr ? E_FAIL : selection_->QueryInterface(riid, object);
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        std::vector<ShellTarget> targets;
        RETURN_IF_FAILED(TryGetTargets(items, targets));
        return LaunchApp(targets);
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        if (flags == nullptr)
        {
            return E_POINTER;
        }

        *flags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        if (commands != nullptr)
        {
            *commands = nullptr;
        }

        return E_NOTIMPL;
    }

private:
    long referenceCount_ = 1;
    IShellItemArray* selection_ = nullptr;
    bool classicInvocation_ = false;
};

bool InsertSeparator(HMENU menu, UINT position)
{
    MENUITEMINFOW item{};
    item.cbSize = sizeof(item);
    item.fMask = MIIM_FTYPE;
    item.fType = MFT_SEPARATOR;
    return InsertMenuItemW(menu, position, TRUE, &item) != FALSE;
}

class ClassicContextMenuHandler final : public IShellExtInit, public IContextMenu
{
public:
    ClassicContextMenuHandler()
    {
        IncrementObjectCount();
    }

    ~ClassicContextMenuHandler()
    {
        if (applicationBitmap_ != nullptr)
        {
            DeleteObject(applicationBitmap_);
        }

        DecrementObjectCount();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** object) override
    {
        if (object == nullptr)
        {
            return E_POINTER;
        }

        *object = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IShellExtInit))
        {
            *object = static_cast<IShellExtInit*>(this);
        }
        else if (IsEqualIID(riid, IID_IContextMenu))
        {
            *object = static_cast<IContextMenu*>(this);
        }
        else
        {
            return E_NOINTERFACE;
        }

        AddRef();
        return S_OK;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&referenceCount_));
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        const auto count = InterlockedDecrement(&referenceCount_);
        if (count == 0)
        {
            delete this;
        }

        return static_cast<ULONG>(count);
    }

    IFACEMETHODIMP Initialize(PCIDLIST_ABSOLUTE, IDataObject* dataObject, HKEY) override
    {
        targets_.clear();
        if (dataObject == nullptr)
        {
            return E_INVALIDARG;
        }

        Microsoft::WRL::ComPtr<IShellItemArray> items;
        RETURN_IF_FAILED(SHCreateShellItemArrayFromDataObject(dataObject, IID_PPV_ARGS(&items)));
        return TryGetTargets(items.Get(), targets_);
    }

    IFACEMETHODIMP QueryContextMenu(
        HMENU menu,
        UINT indexMenu,
        UINT commandIdFirst,
        UINT commandIdLast,
        UINT flags) override
    {
        if ((flags & CMF_DEFAULTONLY) != 0 || targets_.empty())
        {
            return MAKE_HRESULT(SEVERITY_SUCCESS, FACILITY_NULL, 0);
        }

        if (menu == nullptr || commandIdFirst > commandIdLast)
        {
            return E_INVALIDARG;
        }

        if (applicationBitmap_ == nullptr)
        {
            Microsoft::WRL::ComPtr<IWICImagingFactory> factory;
            if (SUCCEEDED(CoCreateInstance(
                    CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory))))
            {
                // The entry still works without its picture.
                applicationBitmap_ = CreateMenuBitmapForIconFile(factory.Get(), GetApplicationIconPath());
            }
        }

        if (!InsertSeparator(menu, indexMenu))
        {
            return HRESULT_FROM_WIN32(GetLastError());
        }

        MENUITEMINFOW item{};
        item.cbSize = sizeof(item);
        item.fMask = MIIM_STRING | MIIM_ID | (applicationBitmap_ != nullptr ? MIIM_BITMAP : 0);
        item.dwTypeData = const_cast<PWSTR>(Title());
        item.wID = commandIdFirst;
        item.hbmpItem = applicationBitmap_;
        if (!InsertMenuItemW(menu, indexMenu + 1, TRUE, &item))
        {
            return HRESULT_FROM_WIN32(GetLastError());
        }

        return MAKE_HRESULT(SEVERITY_SUCCESS, FACILITY_NULL, 1);
    }

    IFACEMETHODIMP InvokeCommand(CMINVOKECOMMANDINFO* commandInfo) override
    {
        if (commandInfo == nullptr)
        {
            return E_POINTER;
        }

        return IS_INTRESOURCE(commandInfo->lpVerb) && LOWORD(commandInfo->lpVerb) == 0
            ? LaunchApp(targets_)
            : E_INVALIDARG;
    }

    IFACEMETHODIMP GetCommandString(
        UINT_PTR commandOffset,
        UINT flags,
        UINT*,
        LPSTR name,
        UINT maximumCharacters) override
    {
        if (name == nullptr || maximumCharacters == 0 || commandOffset != 0)
        {
            return E_INVALIDARG;
        }

        return flags == GCS_VERBW && wcsncpy_s(
                reinterpret_cast<PWSTR>(name), maximumCharacters, L"IconReplacer.ChangeIcon", _TRUNCATE) == 0
            ? S_OK
            : E_NOTIMPL;
    }

private:
    long referenceCount_ = 1;
    std::vector<ShellTarget> targets_;
    HBITMAP applicationBitmap_ = nullptr;
};

class ClassFactory final : public IClassFactory
{
public:
    explicit ClassFactory(ClassKind classKind)
        : classKind_(classKind)
    {
        IncrementObjectCount();
    }

    ~ClassFactory()
    {
        DecrementObjectCount();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** object) override
    {
        if (object == nullptr)
        {
            return E_POINTER;
        }

        *object = nullptr;
        if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory))
        {
            *object = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }

        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&referenceCount_));
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        const auto count = InterlockedDecrement(&referenceCount_);
        if (count == 0)
        {
            delete this;
        }

        return static_cast<ULONG>(count);
    }

    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** object) override
    {
        if (object == nullptr)
        {
            return E_POINTER;
        }

        *object = nullptr;
        if (outer != nullptr)
        {
            return CLASS_E_NOAGGREGATION;
        }

        IUnknown* instance = nullptr;
        if (classKind_ == ClassKind::ClassicContextMenu)
        {
            instance = static_cast<IShellExtInit*>(new (std::nothrow) ClassicContextMenuHandler());
        }
        else
        {
            instance = static_cast<IExplorerCommand*>(new (std::nothrow) ExplorerCommand());
        }

        if (instance == nullptr)
        {
            return E_OUTOFMEMORY;
        }

        const auto result = instance->QueryInterface(riid, object);
        instance->Release();
        return result;
    }

    IFACEMETHODIMP LockServer(BOOL lock) override
    {
        if (lock)
        {
            InterlockedIncrement(&g_lockCount);
        }
        else
        {
            InterlockedDecrement(&g_lockCount);
        }

        return S_OK;
    }

private:
    long referenceCount_ = 1;
    ClassKind classKind_;
};
}

extern "C" BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_instance = instance;
        DisableThreadLibraryCalls(instance);
    }

    return TRUE;
}

extern "C" HRESULT __stdcall DllCanUnloadNow()
{
    return g_objectCount == 0 && g_lockCount == 0 ? S_OK : S_FALSE;
}

extern "C" HRESULT __stdcall DllGetClassObject(REFCLSID clsid, REFIID riid, void** object)
{
    ClassKind classKind;
    if (IsEqualCLSID(clsid, CLSID_IconReplacerChangeIconCommand))
    {
        classKind = ClassKind::ChangeIconCommand;
    }
    else if (IsEqualCLSID(clsid, CLSID_IconReplacerClassicContextMenu))
    {
        classKind = ClassKind::ClassicContextMenu;
    }
    else
    {
        return CLASS_E_CLASSNOTAVAILABLE;
    }

    auto* factory = new (std::nothrow) ClassFactory(classKind);
    if (factory == nullptr)
    {
        return E_OUTOFMEMORY;
    }

    const auto result = factory->QueryInterface(riid, object);
    factory->Release();
    return result;
}
