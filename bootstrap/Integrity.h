#pragma once
#include <bcrypt.h>
#include <cstring>

// Read only the SHA-256 bound into this image by the resource compiler.
namespace integrity {
constexpr char prefix[] = "SF3NEXT-CLIENT-SHA256=";
constexpr size_t tagLength = sizeof(prefix) - 1;

inline std::string expectedClient() {
    HMODULE self = GetModuleHandleW(nullptr);
    HRSRC record = FindResourceW(self, MAKEINTRESOURCEW(201), RT_RCDATA);
    if (!record || SizeofResource(self, record) != tagLength + 64) return {};
    HGLOBAL data = LoadResource(self, record);
    const auto text = data ? static_cast<const char*>(LockResource(data)) : nullptr;
    if (!text || std::memcmp(text, prefix, tagLength)) return {};
    return std::string(text + tagLength, 64);
}

struct File {
    HANDLE value = INVALID_HANDLE_VALUE;
    File() = default;
    File(const File&) = delete;
    File& operator=(const File&) = delete;
    ~File() { if (value != INVALID_HANDLE_VALUE) CloseHandle(value); }

    bool open(const std::wstring& path, bool directory) {
        if (value != INVALID_HANDLE_VALUE) return false;
        const DWORD flags = FILE_FLAG_OPEN_REPARSE_POINT |
            (directory ? FILE_FLAG_BACKUP_SEMANTICS : FILE_FLAG_SEQUENTIAL_SCAN);
        value = CreateFileW(path.c_str(), directory ? FILE_READ_ATTRIBUTES : GENERIC_READ,
            directory ? FILE_SHARE_READ | FILE_SHARE_WRITE : FILE_SHARE_READ,
            nullptr, OPEN_EXISTING, flags, nullptr);
        BY_HANDLE_FILE_INFORMATION info{};
        if (value == INVALID_HANDLE_VALUE || GetFileType(value) != FILE_TYPE_DISK ||
            !GetFileInformationByHandle(value, &info) ||
            (info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) ||
            ((info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0) != directory) return false;
        return directory || (!info.nFileSizeHigh && info.nFileSizeLow &&
                             info.nFileSizeLow <= 192u * 1024u * 1024u && info.nNumberOfLinks == 1);
    }
};

inline bool matches(HANDLE file, const std::string& expected) {
    if (expected.size() != 64 || expected.find_first_not_of("0123456789abcdef") != std::string::npos ||
        expected.find_first_not_of('0') == std::string::npos) return false;
    BCRYPT_ALG_HANDLE alg = nullptr;
    BCRYPT_HASH_HANDLE hash = nullptr;
    if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) < 0) return false;
    bool ok = BCryptCreateHash(alg, &hash, nullptr, 0, nullptr, 0, 0) >= 0;
    BYTE buffer[32768], digest[32]{};
    while (ok) {
        DWORD count = 0;
        ok = ReadFile(file, buffer, sizeof(buffer), &count, nullptr) != FALSE;
        if (!ok || !count) break;
        ok = BCryptHashData(hash, buffer, count, 0) >= 0;
    }
    if (ok) ok = BCryptFinishHash(hash, digest, sizeof(digest), 0) >= 0;
    if (hash) BCryptDestroyHash(hash);
    BCryptCloseAlgorithmProvider(alg, 0);
    if (!ok) return false;
    constexpr char hex[] = "0123456789abcdef";
    for (size_t i = 0; i < sizeof(digest); ++i) {
        if (expected[2*i] != hex[digest[i] >> 4] || expected[2*i+1] != hex[digest[i] & 15]) return false;
    }
    return true;
}

// Keep the checked file open without write or delete sharing through CreateProcessW.
// Also pin the two containing directories against renames during startup.
struct Client {
    File root, system, image;
    bool verify(const std::wstring& dir, const std::string& expected) {
        if (dir.empty() || dir.back() != L'\\' ||
            !root.open(dir.size() == 3 ? dir : dir.substr(0, dir.size()-1), true) ||
            !system.open(dir + L"system", true) ||
            !image.open(dir + L"system\\client.exe", false)) return false;
        return matches(image.value, expected);
    }
};
}
