// Kenshi: Art Of War Online, the one-click setup for Windows. One static .exe, no runtime needed to run it.
//
// Double click: a window in the war table's ink-and-vermilion style checks what the game needs and installs everything:
//   1. Windows 10 or 11, 64-bit, and room on the disk
//   2. Kenshi (Steam, in any library; GOG; or a folder the player picks)
//   3. a Vulkan graphics driver (Meitou draws with Vulkan; a driver cannot be installed for the player, so it only warns)
//   4. the newest stable Meitou game release (VlcekM/MeitouClient, Meitou-<version>-win-x64.zip), checked against its sha256
//   5. the .NET runtime, only if that Meitou build is not self-contained (it reads the build's runtimeconfig.json)
//   6. the war table client (ArtOfWarOnline-<version>-win-x64.zip from the newest client-v* release, or the copy inside this .exe)
//   7. Start menu and desktop shortcuts, and an entry in Windows' "Installed apps" that uninstalls it
// Then the client takes over: it updates Meitou by itself (see client/desktop), in the same folders this writes:
//   %LOCALAPPDATA%\ArtOfWarOnline\meitou\<version>\   (with meitou.local.json naming Kenshi)
//   %LOCALAPPDATA%\ArtOfWarOnline\meitou\current.json  {"version","tag","rid","exe"}
//   %LOCALAPPDATA%\ArtOfWarOnline\client\ArtOfWarOnline.exe
// Kenshi's own folder is never written to.
//
// Command line (also what the tests use): --silent [--kenshi <folder>] [--no-launch], --uninstall [--silent].
// Environment, for tests: AOW_MEITOU_RELEASES and AOW_CLIENT_RELEASES replace the GitHub release-list URLs, AOW_HOME the install folder.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <shlobj.h>
#include <shobjidl.h>
#include <shellapi.h>
#include <winhttp.h>
#include <bcrypt.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cwchar>
#include <filesystem>
#include <fstream>
#include <functional>
#include <iterator>
#include <map>
#include <mutex>
#include <regex>
#include <string>
#include <thread>
#include <vector>
#include "miniz.h"

namespace fs = std::filesystem;

// ---------------------------------------------------------------------------------------------------------------------------------
// What this setup installs from where

static const wchar_t* const kMeitouRepo = L"VlcekM/MeitouClient";
static const wchar_t* const kClientRepo = L"voxgabrieli42/AOW_2.0";
static const wchar_t* const kAppName = L"Kenshi: Art Of War Online";
static const wchar_t* const kFileName = L"Kenshi - Art Of War Online"; // shortcuts and folders: no colon allowed
static const wchar_t* const kAppKey = L"ArtOfWarOnline";
static const wchar_t* const kClientExe = L"ArtOfWarOnline.exe";
#ifndef SETUP_VERSION
#define SETUP_VERSION "0.1.0"
#endif
enum { IDR_CLIENT_ZIP = 300, IDI_APP = 1 };

// ---------------------------------------------------------------------------------------------------------------------------------
// Small helpers

struct Fail { std::wstring text; };
static std::string utf8(const std::wstring& w) {
    if (w.empty()) return {};
    std::string s(WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), nullptr, 0, nullptr, nullptr), 0);
    WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), s.data(), (int)s.size(), nullptr, nullptr);
    return s;
}
static std::wstring wide(const std::string& s) {
    if (s.empty()) return {};
    std::wstring w(MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0), 0);
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), w.data(), (int)w.size());
    return w;
}
static std::wstring env(const wchar_t* name) { wchar_t b[4096]; DWORD n = GetEnvironmentVariableW(name, b, 4096); return n && n < 4096 ? std::wstring(b, n) : L""; }
static std::string readFile(const fs::path& p) { std::ifstream f(p, std::ios::binary); if (!f) return {}; return {std::istreambuf_iterator<char>(f), {}}; }
static void writeFile(const fs::path& p, const std::string& data) { // whole or not at all
    std::error_code e; fs::create_directories(p.parent_path(), e);
    const fs::path t = p.wstring() + L".new";
    { std::ofstream f(t, std::ios::binary); f.write(data.data(), (std::streamsize)data.size()); f.close(); if (!f) throw Fail{L"Cannot write " + p.wstring()}; }
    if (!MoveFileExW(t.c_str(), p.c_str(), MOVEFILE_REPLACE_EXISTING)) { DeleteFileW(t.c_str()); throw Fail{L"Cannot write " + p.wstring()}; }
}
static std::string jsonEscape(const std::string& s) {
    std::string o; for (char c : s) { if (c == '"' || c == '\\') o += '\\'; if ((unsigned char)c < 0x20) { char b[8]; std::snprintf(b, 8, "\\u%04x", c); o += b; } else o += c; } return o;
}
static bool spanish() { return PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_SPANISH; }
static std::wstring T(const wchar_t* en, const wchar_t* es) { static const bool s = spanish(); return s ? es : en; }

// ---------------------------------------------------------------------------------------------------------------------------------
// A small JSON reader: enough for GitHub's release list and a runtimeconfig.json

struct J {
    enum Kind { Null, Bool, Num, Str, Arr, Obj } kind = Null;
    bool b = false; double n = 0; std::string s; std::vector<J> a; std::vector<std::pair<std::string, J>> o;
    const J& operator[](const char* key) const { static const J none; for (auto& kv : o) if (kv.first == key) return kv.second; return none; }
    std::string str() const { return kind == Str ? s : ""; }
};
struct JParser {
    const char* p; const char* end;
    void ws() { while (p < end && (*p == ' ' || *p == '\n' || *p == '\r' || *p == '\t')) p++; }
    [[noreturn]] void bad() { throw Fail{L"Unreadable answer from the server (JSON)"}; }
    static void put(std::string& o, unsigned c) {
        if (c < 0x80) o += (char)c; else if (c < 0x800) { o += (char)(0xC0 | c >> 6); o += (char)(0x80 | (c & 63)); }
        else if (c < 0x10000) { o += (char)(0xE0 | c >> 12); o += (char)(0x80 | (c >> 6 & 63)); o += (char)(0x80 | (c & 63)); }
        else { o += (char)(0xF0 | c >> 18); o += (char)(0x80 | (c >> 12 & 63)); o += (char)(0x80 | (c >> 6 & 63)); o += (char)(0x80 | (c & 63)); }
    }
    unsigned hex4() { if (end - p < 4) bad(); unsigned v = 0; for (int i = 0; i < 4; i++) { char c = *p++; v = v * 16 + (c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : (bad(), 0)); } return v; }
    std::string string() {
        if (p >= end || *p != '"') bad();
        p++; std::string o;
        while (p < end && *p != '"') {
            if (*p != '\\') { o += *p++; continue; }
            if (++p >= end) bad();
            switch (char c = *p++) {
                case 'n': o += '\n'; break; case 't': o += '\t'; break; case 'r': o += '\r'; break; case 'b': o += '\b'; break; case 'f': o += '\f'; break;
                case 'u': { unsigned u = hex4(); if (u >= 0xD800 && u < 0xDC00 && end - p >= 6 && p[0] == '\\' && p[1] == 'u') { p += 2; u = 0x10000 + ((u - 0xD800) << 10) + (hex4() - 0xDC00); } put(o, u); break; }
                default: o += c;
            }
        }
        if (p >= end) bad();
        p++; return o;
    }
    J value(int depth = 0) {
        if (depth > 64) bad();
        ws();
        if (p >= end) bad();
        J j;
        if (*p == '{') {
            j.kind = J::Obj; p++; ws(); if (p < end && *p == '}') { p++; return j; }
            for (;;) { ws(); std::string k = string(); ws(); if (p >= end || *p++ != ':') bad(); j.o.emplace_back(std::move(k), value(depth + 1)); ws(); if (p >= end) bad(); if (*p == ',') { p++; continue; } if (*p++ == '}') break; bad(); }
        } else if (*p == '[') {
            j.kind = J::Arr; p++; ws(); if (p < end && *p == ']') { p++; return j; }
            for (;;) { j.a.push_back(value(depth + 1)); ws(); if (p >= end) bad(); if (*p == ',') { p++; continue; } if (*p++ == ']') break; bad(); }
        } else if (*p == '"') { j.kind = J::Str; j.s = string(); }
        else if (!strncmp(p, "true", std::min<size_t>(4, end - p)) && end - p >= 4) { j.kind = J::Bool; j.b = true; p += 4; }
        else if (!strncmp(p, "false", std::min<size_t>(5, end - p)) && end - p >= 5) { j.kind = J::Bool; p += 5; }
        else if (!strncmp(p, "null", std::min<size_t>(4, end - p)) && end - p >= 4) { p += 4; }
        else { char* e = nullptr; j.n = strtod(p, &e); if (e == p) bad(); j.kind = J::Num; p = e; }
        return j;
    }
};
static J parseJson(const std::string& t) { JParser r{t.data(), t.data() + t.size()}; return r.value(); }

// ---------------------------------------------------------------------------------------------------------------------------------
// Downloads (WinHTTP: follows GitHub's redirects to its asset host, uses the system proxy)

static std::atomic<bool> gCancel{false};
using Progress = std::function<void(uint64_t done, uint64_t total)>;

static void httpGet(const std::wstring& url, const std::function<void(const char*, size_t)>& sink, const Progress& progress = {}, const wchar_t* accept = nullptr) {
    URL_COMPONENTS u{}; u.dwStructSize = sizeof(u); wchar_t host[256] = {}, path[4096] = {};
    u.lpszHostName = host; u.dwHostNameLength = 256; u.lpszUrlPath = path; u.dwUrlPathLength = 4096; u.dwSchemeLength = 1; u.dwExtraInfoLength = 1;
    if (!WinHttpCrackUrl(url.c_str(), 0, 0, &u)) throw Fail{L"Bad address: " + url};
    std::wstring full = std::wstring(path, u.dwUrlPathLength) + (u.lpszExtraInfo ? std::wstring(u.lpszExtraInfo, u.dwExtraInfoLength) : L"");
    const std::wstring agent = L"ArtOfWarOnline-Setup/" + wide(SETUP_VERSION);
    HINTERNET s = WinHttpOpen(agent.c_str(), WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (!s) s = WinHttpOpen(agent.c_str(), WINHTTP_ACCESS_TYPE_DEFAULT_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (!s) throw Fail{L"No network (WinHTTP)"};
    WinHttpSetTimeouts(s, 15000, 15000, 30000, 60000);
    DWORD protocols = WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2 | 0x2000 /* TLS 1.3 */;
    if (!WinHttpSetOption(s, WINHTTP_OPTION_SECURE_PROTOCOLS, &protocols, sizeof(protocols))) { protocols = WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2; WinHttpSetOption(s, WINHTTP_OPTION_SECURE_PROTOCOLS, &protocols, sizeof(protocols)); }
    HINTERNET c = WinHttpConnect(s, host, u.nPort, 0);
    const bool tls = u.nScheme == INTERNET_SCHEME_HTTPS;
    HINTERNET r = c ? WinHttpOpenRequest(c, L"GET", full.c_str(), nullptr, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, tls ? WINHTTP_FLAG_SECURE : 0) : nullptr;
    auto close = [&] { if (r) WinHttpCloseHandle(r); if (c) WinHttpCloseHandle(c); WinHttpCloseHandle(s); };
    std::wstring headers = accept ? std::wstring(L"Accept: ") + accept + L"\r\nX-GitHub-Api-Version: 2022-11-28\r\n" : L"";
    if (!r || !WinHttpSendRequest(r, headers.empty() ? WINHTTP_NO_ADDITIONAL_HEADERS : headers.c_str(), (DWORD)-1L, WINHTTP_NO_REQUEST_DATA, 0, 0, 0) || !WinHttpReceiveResponse(r, nullptr)) {
        const DWORD err = GetLastError(); close(); throw Fail{T(L"Could not reach ", L"No se pudo conectar con ") + host + L" (" + std::to_wstring(err) + L")"};
    }
    DWORD status = 0, n = sizeof(status); WinHttpQueryHeaders(r, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, WINHTTP_HEADER_NAME_BY_INDEX, &status, &n, WINHTTP_NO_HEADER_INDEX);
    if (status != 200) { close(); throw Fail{std::wstring(host) + L" answered HTTP " + std::to_wstring(status) + (status == 403 ? T(L" (GitHub's hourly limit? Try again later.)", L" (¿límite horario de GitHub? Prueba más tarde.)") : L"")}; }
    wchar_t len[32] = {}; DWORD ln = sizeof(len); uint64_t total = 0;
    if (WinHttpQueryHeaders(r, WINHTTP_QUERY_CONTENT_LENGTH, WINHTTP_HEADER_NAME_BY_INDEX, len, &ln, WINHTTP_NO_HEADER_INDEX)) total = _wcstoui64(len, nullptr, 10);
    std::vector<char> buf(1 << 16); uint64_t done = 0;
    for (;;) {
        if (gCancel) { close(); throw Fail{T(L"Cancelled", L"Cancelado")}; }
        DWORD got = 0; if (!WinHttpReadData(r, buf.data(), (DWORD)buf.size(), &got)) { close(); throw Fail{T(L"The download was cut off. Try again.", L"La descarga se cortó. Inténtalo de nuevo.")}; }
        if (!got) break;
        sink(buf.data(), got); done += got; if (progress) progress(done, total);
    }
    close();
    if (total && done != total) throw Fail{T(L"The download was cut off. Try again.", L"La descarga se cortó. Inténtalo de nuevo.")};
}
static std::string httpText(const std::wstring& url) { std::string t; httpGet(url, [&](const char* d, size_t n) { t.append(d, n); }, {}, L"application/vnd.github+json"); return t; }

struct Sha256 {
    BCRYPT_ALG_HANDLE a = nullptr; BCRYPT_HASH_HANDLE h = nullptr;
    Sha256() { BCryptOpenAlgorithmProvider(&a, BCRYPT_SHA256_ALGORITHM, nullptr, 0); BCryptCreateHash(a, &h, nullptr, 0, nullptr, 0, 0); }
    ~Sha256() { if (h) BCryptDestroyHash(h); if (a) BCryptCloseAlgorithmProvider(a, 0); }
    void add(const char* d, size_t n) { BCryptHashData(h, (PUCHAR)d, (ULONG)n, 0); }
    std::string hex() { unsigned char o[32]; char x[65] = {}; BCryptFinishHash(h, o, 32, 0); for (int i = 0; i < 32; i++) std::snprintf(x + 2 * i, 3, "%02x", o[i]); return x; }
};

// Downloads into a file next to `to`, checks the digest when GitHub gives one, then moves it into place.
static void download(const std::wstring& url, const fs::path& to, const std::string& digest, const Progress& progress) {
    std::error_code e; fs::create_directories(to.parent_path(), e);
    const fs::path part = to.wstring() + L".part";
    HANDLE f = CreateFileW(part.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) throw Fail{L"Cannot write " + part.wstring()};
    Sha256 sha;
    try {
        httpGet(url, [&](const char* d, size_t n) { DWORD w = 0; sha.add(d, n); if (!WriteFile(f, d, (DWORD)n, &w, nullptr) || w != n) throw Fail{T(L"The disk is full.", L"El disco está lleno.")}; }, progress);
    } catch (...) { CloseHandle(f); DeleteFileW(part.c_str()); throw; }
    CloseHandle(f);
    if (digest.rfind("sha256:", 0) == 0 && _stricmp(digest.c_str() + 7, sha.hex().c_str()) != 0) {
        DeleteFileW(part.c_str()); throw Fail{T(L"The download does not match its checksum. Try again.", L"La descarga no coincide con su suma de control. Inténtalo de nuevo.")};
    }
    if (!MoveFileExW(part.c_str(), to.c_str(), MOVEFILE_REPLACE_EXISTING)) throw Fail{L"Cannot write " + to.wstring()};
}

// ---------------------------------------------------------------------------------------------------------------------------------
// Zip files (miniz, read through a Windows handle so folders with accents in their names work)

static size_t zipRead(void* h, mz_uint64 at, void* buf, size_t n) {
    OVERLAPPED o{}; o.Offset = (DWORD)at; o.OffsetHigh = (DWORD)(at >> 32); DWORD got = 0;
    return ReadFile((HANDLE)h, buf, (DWORD)n, &got, &o) ? got : 0;
}
static size_t zipWrite(void* h, mz_uint64, const void* buf, size_t n) { DWORD w = 0; return WriteFile((HANDLE)h, buf, (DWORD)n, &w, nullptr) ? w : 0; }

// Unpacks a zip into `dest`. With stripTop, the zip's single top folder is left out (GitHub release zips of Meitou and the client have one).
// Returns the files it wrote, relative to `dest`.
static std::vector<fs::path> unzip(mz_zip_archive& z, const fs::path& dest, bool stripTop, const Progress& progress) {
    const mz_uint count = mz_zip_reader_get_num_files(&z); std::vector<fs::path> wrote;
    std::string top; bool oneTop = stripTop;
    for (mz_uint i = 0; i < count && oneTop; i++) {
        char name[1024]; mz_zip_reader_get_filename(&z, i, name, sizeof(name)); std::string n = name; std::replace(n.begin(), n.end(), '\\', '/');
        const std::string first = n.substr(0, n.find('/'));
        if (n.find('/') == std::string::npos && !mz_zip_reader_is_file_a_directory(&z, i)) oneTop = false;
        else if (top.empty()) top = first; else if (first != top) oneTop = false;
    }
    uint64_t total = 0, done = 0;
    for (mz_uint i = 0; i < count; i++) { mz_zip_archive_file_stat st; if (mz_zip_reader_file_stat(&z, i, &st)) total += st.m_uncomp_size; }
    for (mz_uint i = 0; i < count; i++) {
        if (gCancel) throw Fail{T(L"Cancelled", L"Cancelado")};
        mz_zip_archive_file_stat st; if (!mz_zip_reader_file_stat(&z, i, &st)) throw Fail{T(L"The download is damaged.", L"La descarga está dañada.")};
        std::string n = st.m_filename; std::replace(n.begin(), n.end(), '\\', '/');
        if (oneTop && !top.empty()) { if (n.size() <= top.size() + 1) continue; n = n.substr(top.size() + 1); }
        const fs::path rel = fs::path(wide(n)).lexically_normal();
        if (n.empty() || rel.is_absolute() || rel.has_root_name() || rel.begin()->wstring() == L"..") continue; // nothing outside dest
        const fs::path to = dest / rel; std::error_code e;
        if (st.m_is_directory) { fs::create_directories(to, e); continue; }
        fs::create_directories(to.parent_path(), e);
        HANDLE f = CreateFileW(to.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (f == INVALID_HANDLE_VALUE) throw Fail{T(L"Cannot write ", L"No se puede escribir ") + to.wstring() + T(L". Is the game open?", L". ¿Está abierto el juego?")};
        const bool ok = mz_zip_reader_extract_to_callback(&z, i, zipWrite, f, 0); CloseHandle(f);
        if (!ok) throw Fail{T(L"The download is damaged.", L"La descarga está dañada.")};
        wrote.push_back(rel); done += st.m_uncomp_size; if (progress) progress(done, total);
    }
    return wrote;
}
static std::vector<fs::path> unzipFile(const fs::path& zip, const fs::path& dest, bool stripTop, const Progress& progress) {
    HANDLE f = CreateFileW(zip.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) throw Fail{L"Cannot read " + zip.wstring()};
    LARGE_INTEGER size{}; GetFileSizeEx(f, &size);
    mz_zip_archive z{}; z.m_pRead = zipRead; z.m_pIO_opaque = f;
    if (!mz_zip_reader_init(&z, (mz_uint64)size.QuadPart, 0)) { CloseHandle(f); throw Fail{T(L"The download is not a valid zip.", L"La descarga no es un zip válido.")}; }
    try { auto w = unzip(z, dest, stripTop, progress); mz_zip_reader_end(&z); CloseHandle(f); return w; }
    catch (...) { mz_zip_reader_end(&z); CloseHandle(f); throw; }
}
static bool unzipResource(int id, const fs::path& dest, const Progress& progress) {
    HRSRC r = FindResourceW(nullptr, MAKEINTRESOURCEW(id), RT_RCDATA); if (!r) return false;
    const void* data = LockResource(LoadResource(nullptr, r)); const DWORD size = SizeofResource(nullptr, r);
    mz_zip_archive z{}; if (!mz_zip_reader_init_mem(&z, data, size, 0)) throw Fail{T(L"This setup is damaged. Download it again.", L"Este instalador está dañado. Vuelve a descargarlo.")};
    try { unzip(z, dest, true, progress); mz_zip_reader_end(&z); return true; } catch (...) { mz_zip_reader_end(&z); throw; }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// GitHub releases

struct Release { std::string tag, version, assetUrl, digest; uint64_t size = 0; };
static std::vector<int> versionParts(const std::string& v) { std::vector<int> o; static const std::regex digits("\\d+"); for (std::sregex_iterator i(v.begin(), v.end(), digits), e; i != e && o.size() < 4; ++i) o.push_back(std::stoi((*i)[0])); return o; }
static bool newer(const std::string& a, const std::string& b) { return versionParts(a) > versionParts(b); }

// The newest full (not pre-release) release whose tag starts with `prefix` and that carries an asset named prefixName+version+suffix.
static Release newestRelease(const std::wstring& listUrl, const std::string& tagPrefix, const std::string& assetPrefix, const std::string& assetSuffix) {
    const J list = parseJson(httpText(listUrl)); Release best;
    if (list.kind != J::Arr) throw Fail{T(L"GitHub did not list the releases. Try again later.", L"GitHub no dio la lista de versiones. Prueba más tarde.")};
    for (const J& r : list.a) {
        const std::string tag = r["tag_name"].str();
        if (r["draft"].b || r["prerelease"].b || tag.rfind(tagPrefix, 0) != 0) continue;
        const std::string version = tag.substr(tagPrefix.size());
        if (versionParts(version).empty() || (!best.tag.empty() && !newer(version, best.version))) continue;
        for (const J& a : r["assets"].a) {
            const std::string name = a["name"].str();
            if (name == assetPrefix + version + assetSuffix) { best = {tag, version, a["browser_download_url"].str(), a["digest"].str(), (uint64_t)a["size"].n}; break; }
        }
    }
    return best;
}
static std::wstring releasesUrl(const wchar_t* repo, const wchar_t* override) {
    const std::wstring o = env(override); return !o.empty() ? o : L"https://api.github.com/repos/" + std::wstring(repo) + L"/releases?per_page=100";
}

// ---------------------------------------------------------------------------------------------------------------------------------
// Finding Kenshi

static std::wstring regString(HKEY root, const std::wstring& key, const wchar_t* value, DWORD view = 0) {
    wchar_t v[2048]; DWORD n = sizeof(v);
    return RegGetValueW(root, key.c_str(), value, RRF_RT_REG_SZ | view, nullptr, v, &n) == ERROR_SUCCESS ? v : L"";
}
static fs::path kenshiExe(const fs::path& dir) {
    for (const wchar_t* n : {L"kenshi_x64.exe", L"kenshi_GOG_x64.exe"}) { const DWORD a = GetFileAttributesW((dir / n).c_str()); if (a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY)) return dir / n; }
    return {};
}
static std::vector<std::wstring> subkeys(HKEY root, const std::wstring& key, REGSAM view) {
    std::vector<std::wstring> o; HKEY k; if (RegOpenKeyExW(root, key.c_str(), 0, KEY_READ | view, &k) != ERROR_SUCCESS) return o;
    wchar_t name[256]; for (DWORD i = 0;; i++) { DWORD n = 256; if (RegEnumKeyExW(k, i, name, &n, nullptr, nullptr, nullptr, nullptr) != ERROR_SUCCESS) break; o.push_back(key + L"\\" + name); }
    RegCloseKey(k); return o;
}
static bool gSilentLog = false;
static fs::path findKenshi() {
    std::vector<fs::path> dirs;
    // Steam: its own folder and every library in libraryfolders.vdf (another disk too)
    for (const std::wstring& steam : {regString(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath"), regString(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Valve\\Steam", L"InstallPath", RRF_SUBKEY_WOW6432KEY)}) {
        if (steam.empty()) continue;
        dirs.push_back(fs::path(steam) / L"steamapps" / L"common" / L"Kenshi");
        const std::string vdf = readFile(fs::path(steam) / L"steamapps" / L"libraryfolders.vdf"); const std::regex path("\"path\"\\s+\"([^\"]+)\"");
        for (std::sregex_iterator i(vdf.begin(), vdf.end(), path), end; i != end; ++i)
            dirs.push_back(fs::path(wide(std::regex_replace((*i)[1].str(), std::regex("\\\\\\\\"), "\\"))) / L"steamapps" / L"common" / L"Kenshi");
    }
    dirs.push_back(regString(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Steam App 233860", L"InstallLocation", RRF_SUBKEY_WOW6464KEY));
    // GOG Galaxy and GOG's offline installer
    for (REGSAM view : {KEY_WOW64_32KEY, KEY_WOW64_64KEY})
        for (const std::wstring& k : subkeys(HKEY_LOCAL_MACHINE, L"SOFTWARE\\GOG.com\\Games", view)) {
            const DWORD v = view == KEY_WOW64_32KEY ? RRF_SUBKEY_WOW6432KEY : RRF_SUBKEY_WOW6464KEY;
            if (_wcsicmp(regString(HKEY_LOCAL_MACHINE, k, L"gameName", v).c_str(), L"Kenshi") == 0) dirs.push_back(regString(HKEY_LOCAL_MACHINE, k, L"path", v));
        }
    // Any installer's uninstall entry called Kenshi
    for (HKEY root : {HKEY_LOCAL_MACHINE, HKEY_CURRENT_USER})
        for (REGSAM view : {KEY_WOW64_32KEY, KEY_WOW64_64KEY})
            for (const std::wstring& k : subkeys(root, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", view)) {
                const DWORD v = view == KEY_WOW64_32KEY ? RRF_SUBKEY_WOW6432KEY : RRF_SUBKEY_WOW6464KEY;
                if (_wcsnicmp(regString(root, k, L"DisplayName", v).c_str(), L"Kenshi", 6) == 0) dirs.push_back(regString(root, k, L"InstallLocation", v));
            }
    for (const wchar_t* d : {L"C:\\GOG Games\\Kenshi", L"C:\\Program Files (x86)\\GOG Galaxy\\Games\\Kenshi", L"C:\\Program Files\\GOG Galaxy\\Games\\Kenshi", L"C:\\Games\\Kenshi"}) dirs.push_back(d);
    for (auto& d : dirs) if (!d.empty() && !kenshiExe(d).empty()) return fs::path(d).make_preferred();
    if (gSilentLog) for (auto& d : dirs) if (!d.empty()) std::printf("    not in %s\n", utf8(d.wstring()).c_str());
    return {};
}

// ---------------------------------------------------------------------------------------------------------------------------------
// Vulkan: loads the driver's loader and asks for a GPU, without the Vulkan SDK's headers

static std::wstring vulkanGpu(bool& ok) {
    ok = false; HMODULE m = LoadLibraryW(L"vulkan-1.dll"); if (!m) return T(L"no Vulkan driver found", L"no hay controlador Vulkan");
    struct App { int sType; const void* next; const char* name; uint32_t ver; const char* engine; uint32_t ever; uint32_t api; };
    struct Info { int sType; const void* next; uint32_t flags; const App* app; uint32_t nl; const char* const* l; uint32_t ne; const char* const* e; };
    using Create = int(__stdcall*)(const Info*, const void*, void**); using Enum = int(__stdcall*)(void*, uint32_t*, void**);
    using Props = void(__stdcall*)(void*, void*); using Destroy = void(__stdcall*)(void*, const void*);
    auto create = (Create)(void*)GetProcAddress(m, "vkCreateInstance"); auto enumerate = (Enum)(void*)GetProcAddress(m, "vkEnumeratePhysicalDevices");
    auto props = (Props)(void*)GetProcAddress(m, "vkGetPhysicalDeviceProperties"); auto destroy = (Destroy)(void*)GetProcAddress(m, "vkDestroyInstance");
    std::wstring out = T(L"the Vulkan driver does not start", L"el controlador Vulkan no arranca");
    if (create && enumerate && props && destroy) {
        App app{0, nullptr, "ArtOfWarOnline-Setup", 1, nullptr, 0, (1u << 22) | (2u << 12)}; Info info{1, nullptr, 0, &app, 0, nullptr, 0, nullptr}; void* inst = nullptr;
        if (create(&info, nullptr, &inst) == 0 && inst) {
            uint32_t n = 0; enumerate(inst, &n, nullptr); std::vector<void*> gpus(n); if (n) enumerate(inst, &n, gpus.data());
            std::wstring best; int bestType = -1;
            for (void* g : gpus) {
                alignas(16) unsigned char p[4096] = {}; props(g, p); // apiVersion, driverVersion, vendorID, deviceID, deviceType, deviceName[256]
                uint32_t api; int type; memcpy(&api, p, 4); memcpy(&type, p + 16, 4);
                const int rank = type == 2 ? 3 : type == 1 ? 2 : 1; // discrete, integrated, other
                if (api >= ((1u << 22) | (2u << 12)) && rank > bestType) { bestType = rank; best = wide(std::string((const char*)p + 20, strnlen((const char*)p + 20, 256))); }
            }
            destroy(inst, nullptr);
            if (!best.empty()) { ok = true; out = best; } else out = n ? T(L"the graphics card's driver is too old for Vulkan 1.2", L"el controlador de la tarjeta gráfica es demasiado antiguo para Vulkan 1.2") : T(L"no graphics card answers through Vulkan", L"ninguna tarjeta gráfica responde por Vulkan");
        }
    }
    FreeLibrary(m); return out;
}

// ---------------------------------------------------------------------------------------------------------------------------------
// .NET: only when the Meitou build is framework-dependent (today's releases are self-contained and need nothing)

static bool dotnetHas(const std::string& name, const std::string& version) {
    const auto want = versionParts(version); if (want.size() < 2) return false;
    for (const wchar_t* root : {L"ProgramFiles", L"ProgramW6432"}) {
        const fs::path dir = fs::path(env(root)) / L"dotnet" / L"shared" / wide(name); std::error_code e;
        for (auto& d : fs::directory_iterator(dir, e)) { const auto have = versionParts(utf8(d.path().filename().wstring())); if (have.size() >= 2 && have[0] == want[0] && have >= want) return true; }
    }
    return false;
}
// Returns the frameworks this build needs that are missing, as {name, version}.
static std::vector<std::pair<std::string, std::string>> dotnetMissing(const fs::path& gameDir) {
    std::vector<std::pair<std::string, std::string>> missing; std::error_code e;
    for (auto& f : fs::directory_iterator(gameDir, e)) {
        const std::wstring n = f.path().filename().wstring(), suffix = L".runtimeconfig.json";
        if (n.size() <= suffix.size() || _wcsicmp(n.c_str() + n.size() - suffix.size(), suffix.c_str()) != 0) continue;
        J cfg; try { cfg = parseJson(readFile(f.path())); } catch (...) { continue; }
        const J& o = cfg["runtimeOptions"]; if (o["includedFrameworks"].kind == J::Arr) continue; // self-contained
        std::vector<J> fw = o["frameworks"].a; if (o["framework"].kind == J::Obj) fw.push_back(o["framework"]);
        for (const J& x : fw) if (!dotnetHas(x["name"].str(), x["version"].str())) missing.push_back({x["name"].str(), x["version"].str()});
    }
    return missing;
}
static void installDotnet(const std::string& name, const std::string& version, const fs::path& temp, const Progress& progress) {
    const auto v = versionParts(version); const std::wstring channel = std::to_wstring(v[0]) + L"." + std::to_wstring(v[1]);
    const std::wstring kind = name == "Microsoft.WindowsDesktop.App" ? L"windowsdesktop-runtime" : name == "Microsoft.AspNetCore.App" ? L"aspnetcore-runtime" : L"dotnet-runtime";
    const fs::path exe = temp / (kind + L"-" + channel + L"-win-x64.exe");
    download(L"https://aka.ms/dotnet/" + channel + L"/" + kind + L"-win-x64.exe", exe, "", progress);
    SHELLEXECUTEINFOW s{}; s.cbSize = sizeof(s); s.fMask = SEE_MASK_NOCLOSEPROCESS; s.lpVerb = L"runas"; s.lpFile = exe.c_str(); s.lpParameters = L"/install /quiet /norestart"; s.nShow = SW_HIDE;
    if (!ShellExecuteExW(&s) || !s.hProcess) throw Fail{T(L".NET was not installed (Windows asked for permission and it was refused).", L".NET no se instaló (Windows pidió permiso y se denegó).")};
    WaitForSingleObject(s.hProcess, INFINITE); DWORD code = 1; GetExitCodeProcess(s.hProcess, &code); CloseHandle(s.hProcess);
    std::error_code e; fs::remove(exe, e);
    if (code != 0 && code != 3010 && code != 1641) throw Fail{L".NET setup failed (" + std::to_wstring(code) + L")"};
}

// ---------------------------------------------------------------------------------------------------------------------------------
// Shortcuts and Windows' list of installed apps

static void shortcut(const fs::path& lnk, const fs::path& target, const fs::path& workDir, const std::wstring& args, const std::wstring& about) {
    IShellLinkW* l = nullptr; if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_IShellLinkW, (void**)&l))) return;
    l->SetPath(target.c_str()); l->SetWorkingDirectory(workDir.c_str()); l->SetArguments(args.c_str()); l->SetDescription(about.c_str()); l->SetIconLocation(target.c_str(), 0);
    IPersistFile* p = nullptr; if (SUCCEEDED(l->QueryInterface(IID_IPersistFile, (void**)&p))) { std::error_code e; fs::create_directories(lnk.parent_path(), e); p->Save(lnk.c_str(), TRUE); p->Release(); }
    l->Release();
}
static fs::path knownFolder(REFKNOWNFOLDERID id) { PWSTR p = nullptr; fs::path o; if (SUCCEEDED(SHGetKnownFolderPath(id, 0, nullptr, &p))) o = p; CoTaskMemFree(p); return o; }
static fs::path homeDir() { const std::wstring o = env(L"AOW_HOME"); return !o.empty() ? fs::path(o) : knownFolder(FOLDERID_LocalAppData) / kAppKey; }
static const std::wstring kUninstallKey = std::wstring(L"Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\") + kAppKey;
static void regSet(HKEY k, const wchar_t* name, const std::wstring& v) { RegSetValueExW(k, name, 0, REG_SZ, (const BYTE*)v.c_str(), (DWORD)((v.size() + 1) * sizeof(wchar_t))); }
static void regSet(HKEY k, const wchar_t* name, DWORD v) { RegSetValueExW(k, name, 0, REG_DWORD, (const BYTE*)&v, sizeof(v)); }
static uint64_t folderSize(const fs::path& d) { uint64_t s = 0; std::error_code e; for (auto& f : fs::recursive_directory_iterator(d, e)) if (f.is_regular_file(e)) s += f.file_size(e); return s; }

// ---------------------------------------------------------------------------------------------------------------------------------
// The steps, shared by the window and --silent

enum class St { Waiting, Working, Done, Warn, Failed, Skipped };
struct Step { std::wstring title, detail; St state = St::Waiting; };
struct Model {
    std::mutex m; std::vector<Step> steps; double progress = -1; std::wstring progressText;
    bool running = false, finished = false, failed = false; std::wstring error; fs::path launch, launchDir;
} gModel;
static HWND gWnd = nullptr; static bool gSilent = false;
static void changed() { if (gWnd) PostMessageW(gWnd, WM_APP, 0, 0); }
static void set(size_t i, St s, const std::wstring& detail) {
    { std::lock_guard<std::mutex> l(gModel.m); gModel.steps[i].state = s; gModel.steps[i].detail = detail; if (s != St::Working) { gModel.progress = -1; gModel.progressText.clear(); } }
    if (gSilent) { static const char* mark[] = {" ", "..", "ok", "!!", "XX", "--"}; std::printf("%-3s %s: %s\n", mark[(int)s], utf8(gModel.steps[i].title).c_str(), utf8(detail).c_str()); std::fflush(stdout); }
    changed();
}
static Progress bar(const std::wstring& what) {
    return [what](uint64_t done, uint64_t total) {
        static DWORD last = 0; const DWORD now = GetTickCount(); if (now - last < 50 && done != total) return; last = now;
        wchar_t t[160]; if (total) std::swprintf(t, 160, L"%ls  %.1f / %.1f MB", what.c_str(), done / 1048576.0, total / 1048576.0); else std::swprintf(t, 160, L"%ls  %.1f MB", what.c_str(), done / 1048576.0);
        { std::lock_guard<std::mutex> l(gModel.m); gModel.progress = total ? (double)done / total : -1; gModel.progressText = t; }
        changed();
    };
}

static fs::path pickFolder(HWND owner) { // runs on the window's thread
    IFileOpenDialog* d = nullptr; fs::path out;
    if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_IFileOpenDialog, (void**)&d))) return out;
    DWORD o = 0; d->GetOptions(&o); d->SetOptions(o | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM);
    const std::wstring title = T(L"Where is Kenshi? Choose the folder with kenshi_x64.exe", L"¿Dónde está Kenshi? Elige la carpeta con kenshi_x64.exe"); d->SetTitle(title.c_str());
    if (SUCCEEDED(d->Show(owner))) { IShellItem* i = nullptr; if (SUCCEEDED(d->GetResult(&i))) { PWSTR p = nullptr; if (SUCCEEDED(i->GetDisplayName(SIGDN_FILESYSPATH, &p))) { out = p; CoTaskMemFree(p); } i->Release(); } }
    d->Release(); return out;
}
enum { WM_PICK = WM_APP + 1 };

static fs::path gKenshiArg;
static void installAll() {
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    const fs::path home = homeDir(), meitouRoot = home / L"meitou", clientDir = home / L"client", temp = home / L"downloads";
    size_t step = 0; std::error_code e;
    try {
        // 1. Windows
        set(step, St::Working, L"");
        {
            using RtlGetVersionFn = LONG(WINAPI*)(OSVERSIONINFOW*); OSVERSIONINFOW v{}; v.dwOSVersionInfoSize = sizeof(v);
            if (auto f = (RtlGetVersionFn)(void*)GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion")) f(&v);
            fs::create_directories(home, e); ULARGE_INTEGER free{}; GetDiskFreeSpaceExW(home.c_str(), &free, nullptr, nullptr);
            const std::wstring name = v.dwMajorVersion >= 10 ? (v.dwBuildNumber >= 22000 ? L"Windows 11" : L"Windows 10") : L"Windows " + std::to_wstring(v.dwMajorVersion) + L"." + std::to_wstring(v.dwMinorVersion);
            wchar_t gb[64]; std::swprintf(gb, 64, L"%.1f GB", free.QuadPart / 1073741824.0);
            if (v.dwMajorVersion < 10) throw Fail{name + T(L": Meitou needs Windows 10 or 11, 64-bit.", L": Meitou necesita Windows 10 u 11 de 64 bits.")};
            if (free.QuadPart && free.QuadPart < 3ull << 30) set(step, St::Warn, name + L" 64-bit · " + gb + T(L" free, 3 GB recommended", L" libres, se recomiendan 3 GB"));
            else set(step, St::Done, name + L" 64-bit · " + gb + T(L" free", L" libres"));
        }
        // 2. Kenshi
        set(++step, St::Working, T(L"searching Steam and GOG…", L"buscando en Steam y GOG…"));
        fs::path kenshi = !gKenshiArg.empty() ? gKenshiArg : findKenshi();
        while (kenshi.empty() || kenshiExe(kenshi).empty()) {
            if (gSilent || !gWnd) throw Fail{T(L"Kenshi was not found. Install it from Steam or GOG, or pass --kenshi <folder>.", L"No se encontró Kenshi. Instálalo desde Steam o GOG, o usa --kenshi <carpeta>.")};
            set(step, St::Working, T(L"not found by itself: choose the Kenshi folder", L"no se encontró solo: elige la carpeta de Kenshi"));
            fs::path picked; SendMessageW(gWnd, WM_PICK, 0, (LPARAM)&picked);
            if (picked.empty()) throw Fail{T(L"Kenshi is needed: Meitou plays your own copy of it. Buy it on Steam or GOG, then run this again.", L"Hace falta Kenshi: Meitou usa tu propia copia. Cómpralo en Steam o GOG y vuelve a ejecutar esto.")};
            if (kenshiExe(picked).empty() && !kenshiExe(picked / L"Kenshi").empty()) picked /= L"Kenshi";
            kenshi = picked;
        }
        set(step, St::Done, kenshi.wstring());
        // 3. Vulkan
        set(++step, St::Working, L"");
        { bool ok; const std::wstring gpu = vulkanGpu(ok); set(step, ok ? St::Done : St::Warn, ok ? gpu : gpu + T(L". Update your graphics driver (NVIDIA, AMD or Intel's site) before playing.", L". Actualiza el controlador gráfico (web de NVIDIA, AMD o Intel) antes de jugar.")); }
        // 4. Meitou
        set(++step, St::Working, T(L"asking GitHub for the newest release…", L"consultando la última versión en GitHub…"));
        const Release meitou = newestRelease(releasesUrl(kMeitouRepo, L"AOW_MEITOU_RELEASES"), "v", "Meitou-", "-win-x64.zip");
        if (meitou.tag.empty()) throw Fail{T(L"No Meitou release for Windows was found on GitHub.", L"No hay versión de Meitou para Windows en GitHub.")};
        const fs::path gameDir = meitouRoot / wide(meitou.version);
        fs::path exe; for (const wchar_t* n : {L"MeitouClient.exe", L"meitou.exe"}) if (fs::is_regular_file(gameDir / n, e)) { exe = gameDir / n; break; }
        const std::string current = readFile(meitouRoot / L"current.json");
        if (exe.empty() || current.find("\"" + meitou.version + "\"") == std::string::npos) {
            if (exe.empty()) {
                const fs::path zip = temp / wide("Meitou-" + meitou.version + "-win-x64.zip");
                set(step, St::Working, L"Meitou " + wide(meitou.version) + T(L": downloading", L": descargando"));
                download(wide(meitou.assetUrl), zip, meitou.digest, bar(T(L"Meitou ", L"Meitou ") + wide(meitou.version)));
                set(step, St::Working, L"Meitou " + wide(meitou.version) + T(L": unpacking", L": descomprimiendo"));
                const fs::path staging = meitouRoot / (wide(meitou.version) + L".unpacking"); fs::remove_all(staging, e);
                unzipFile(zip, staging, true, bar(T(L"Unpacking", L"Descomprimiendo")));
                fs::remove_all(gameDir, e); fs::rename(staging, gameDir, e); if (e) throw Fail{L"Cannot write " + gameDir.wstring()};
                fs::remove(zip, e);
                for (const wchar_t* n : {L"MeitouClient.exe", L"meitou.exe"}) if (fs::is_regular_file(gameDir / n, e)) { exe = gameDir / n; break; }
                if (exe.empty()) throw Fail{T(L"This Meitou release has no MeitouClient.exe.", L"Esta versión de Meitou no tiene MeitouClient.exe.")};
            }
            writeFile(meitouRoot / L"current.json", "{\n  \"version\": \"" + jsonEscape(meitou.version) + "\",\n  \"tag\": \"" + jsonEscape(meitou.tag) + "\",\n  \"rid\": \"win-x64\",\n  \"exe\": \"" + jsonEscape(utf8(exe.filename().wstring())) + "\"\n}\n");
        }
        writeFile(gameDir / L"meitou.local.json", "{ \"kenshiPath\": \"" + jsonEscape(utf8(kenshi.wstring())) + "\" }\n");
        set(step, St::Done, L"Meitou " + wide(meitou.version) + L" · " + gameDir.wstring());
        // 5. .NET
        set(++step, St::Working, L"");
        {
            const auto missing = dotnetMissing(gameDir);
            if (missing.empty()) set(step, St::Done, T(L"included in Meitou (self-contained): nothing to install", L"incluido en Meitou (autocontenido): nada que instalar"));
            for (auto& [name, version] : missing) {
                set(step, St::Working, wide(name + " " + version) + T(L": downloading from Microsoft", L": descargando de Microsoft"));
                installDotnet(name, version, temp, bar(L".NET " + wide(version)));
                set(step, St::Done, wide(name + " " + version) + T(L" installed", L" instalado"));
            }
        }
        // 6. The war table client
        set(++step, St::Working, T(L"asking GitHub for the newest client…", L"consultando el último cliente en GitHub…"));
        {
            Release client; std::wstring why;
            try { client = newestRelease(releasesUrl(kClientRepo, L"AOW_CLIENT_RELEASES"), "client-v", "ArtOfWarOnline-", "-win-x64.zip"); } catch (const Fail& f) { why = f.text; }
            const fs::path staging = home / L"client.unpacking"; fs::remove_all(staging, e);
            std::wstring version;
            if (!client.tag.empty()) {
                const fs::path zip = temp / wide("ArtOfWarOnline-" + client.version + "-win-x64.zip");
                set(step, St::Working, T(L"client ", L"cliente ") + wide(client.version) + T(L": downloading", L": descargando"));
                download(wide(client.assetUrl), zip, client.digest, bar(T(L"War table ", L"Mesa de guerra ") + wide(client.version)));
                unzipFile(zip, staging, true, bar(T(L"Unpacking", L"Descomprimiendo"))); fs::remove(zip, e); version = wide(client.version);
            } else if (unzipResource(IDR_CLIENT_ZIP, staging, bar(T(L"Unpacking", L"Descomprimiendo")))) version = T(L"bundled copy", L"copia incluida");
            if (version.empty()) {
                set(step, St::Warn, T(L"no client release yet", L"aún no hay versión del cliente") + (why.empty() ? L"" : L" (" + why + L")") + T(L". Meitou is installed; run this again once it is published.", L". Meitou está instalado; ejecuta esto de nuevo cuando se publique."));
            } else {
                if (!fs::is_regular_file(staging / kClientExe, e)) throw Fail{T(L"The client download has no ArtOfWarOnline.exe.", L"La descarga del cliente no tiene ArtOfWarOnline.exe.")};
                // keep the player's settings: they live beside the folder, in client-settings.json, which this never touches
                const fs::path old = home / L"client.old"; fs::remove_all(old, e);
                if (fs::exists(clientDir, e)) { fs::rename(clientDir, old, e); if (e) throw Fail{T(L"The war table is open. Close it and try again.", L"La mesa de guerra está abierta. Ciérrala e inténtalo de nuevo.")}; }
                fs::rename(staging, clientDir, e); if (e) throw Fail{L"Cannot write " + clientDir.wstring()};
                fs::remove_all(old, e);
                std::lock_guard<std::mutex> l(gModel.m); gModel.launch = clientDir / kClientExe; gModel.launchDir = clientDir;
            }
            if (!version.empty()) set(step, St::Done, version + L" · " + clientDir.wstring());
        }
        // 7. Shortcuts and uninstall entry
        set(++step, St::Working, L"");
        {
            wchar_t self[MAX_PATH]; GetModuleFileNameW(nullptr, self, MAX_PATH); const fs::path setup = home / L"ArtOfWarOnline-Setup.exe";
            if (_wcsicmp(fs::path(self).lexically_normal().c_str(), setup.lexically_normal().c_str()) != 0) CopyFileW(self, setup.c_str(), FALSE);
            const fs::path target = gModel.launch.empty() ? setup : gModel.launch, dir = gModel.launch.empty() ? home : gModel.launchDir;
            const std::wstring about = std::wstring(kAppName) + T(L", powered by Meitou", L", con Meitou");
            const fs::path start = knownFolder(FOLDERID_Programs) / kFileName;
            shortcut(start / (std::wstring(kFileName) + L".lnk"), target, dir, L"", about);
            shortcut(start / (T(L"Uninstall ", L"Desinstalar ") + kFileName + L".lnk"), setup, home, L"--uninstall", T(L"Remove ", L"Quitar ") + kAppName);
            shortcut(knownFolder(FOLDERID_Desktop) / (std::wstring(kFileName) + L".lnk"), target, dir, L"", about);
            HKEY k; if (RegCreateKeyExW(HKEY_CURRENT_USER, kUninstallKey.c_str(), 0, nullptr, 0, KEY_WRITE, nullptr, &k, nullptr) == ERROR_SUCCESS) {
                regSet(k, L"DisplayName", kAppName); regSet(k, L"DisplayVersion", wide(SETUP_VERSION)); regSet(k, L"Publisher", L"Art Of War Online");
                regSet(k, L"DisplayIcon", target.wstring()); regSet(k, L"InstallLocation", home.wstring());
                regSet(k, L"UninstallString", L"\"" + setup.wstring() + L"\" --uninstall"); regSet(k, L"QuietUninstallString", L"\"" + setup.wstring() + L"\" --uninstall --silent");
                regSet(k, L"URLInfoAbout", L"https://github.com/" + std::wstring(kClientRepo)); regSet(k, L"NoModify", 1); regSet(k, L"NoRepair", 1);
                regSet(k, L"EstimatedSize", (DWORD)(folderSize(home) / 1024)); RegCloseKey(k);
            }
            fs::remove_all(temp, e);
            set(step, St::Done, T(L"Start menu and desktop", L"menú Inicio y escritorio"));
        }
        std::lock_guard<std::mutex> l(gModel.m); gModel.finished = true;
    } catch (const Fail& f) {
        set(step, St::Failed, f.text); std::lock_guard<std::mutex> l(gModel.m); gModel.failed = true; gModel.error = f.text;
    } catch (const std::exception& x) {
        set(step, St::Failed, wide(x.what())); std::lock_guard<std::mutex> l(gModel.m); gModel.failed = true; gModel.error = wide(x.what());
    }
    { std::lock_guard<std::mutex> l(gModel.m); gModel.running = false; }
    changed(); CoUninitialize();
}

// Deletes a folder and everything in it, and never goes through a link: the link goes, what it leads to stays. The client shows the game a folder with
// links to the player's Kenshi (client/desktop/lib/mods.js), and this compiler's fs::remove_all would empty Kenshi through them.
static void removeTree(const fs::path& p) {
    const DWORD a = GetFileAttributesW(p.c_str()); if (a == INVALID_FILE_ATTRIBUTES) return;
    if (a & FILE_ATTRIBUTE_READONLY) SetFileAttributesW(p.c_str(), a & ~FILE_ATTRIBUTE_READONLY);
    if (!(a & FILE_ATTRIBUTE_DIRECTORY)) { DeleteFileW(p.c_str()); return; }
    if (!(a & FILE_ATTRIBUTE_REPARSE_POINT)) {
        WIN32_FIND_DATAW f; const HANDLE h = FindFirstFileW((p / L"*").c_str(), &f);
        if (h != INVALID_HANDLE_VALUE) { do { if (wcscmp(f.cFileName, L".") && wcscmp(f.cFileName, L"..")) removeTree(p / f.cFileName); } while (FindNextFileW(h, &f)); FindClose(h); }
    }
    RemoveDirectoryW(p.c_str()); // of a link, only the link
}

static int uninstallAll(bool silent) {
    const fs::path home = homeDir();
    if (!silent && MessageBoxW(nullptr, (T(L"Remove ", L"¿Quitar ") + kAppName + T(L" (the war table and its copy of Meitou)?\nKenshi and your Kenshi saves are not touched.", L" (la mesa de guerra y su copia de Meitou)?\nKenshi y tus partidas de Kenshi no se tocan.")).c_str(), kAppName, MB_YESNO | MB_ICONQUESTION) != IDYES) return 1;
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED); std::error_code e;
    const fs::path start = knownFolder(FOLDERID_Programs) / kFileName; fs::remove_all(start, e);
    fs::remove(knownFolder(FOLDERID_Desktop) / (std::wstring(kFileName) + L".lnk"), e);
    RegDeleteTreeW(HKEY_CURRENT_USER, kUninstallKey.c_str());
    for (const wchar_t* d : {L"client", L"meitou", L"downloads", L"client.old", L"client.unpacking"}) removeTree(home / d);
    removeTree(home.wstring() + L"-Game"); // the server's mods, and links to Kenshi
    wchar_t self[MAX_PATH]; GetModuleFileNameW(nullptr, self, MAX_PATH);
    if (fs::path(self).parent_path().lexically_normal() == home.lexically_normal()) { // this file is running: remove the rest once it exits
        const std::wstring cmd = L"cmd.exe /d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + home.wstring() + L"\"";
        STARTUPINFOW si{}; si.cb = sizeof(si); PROCESS_INFORMATION pi{}; std::wstring c = cmd;
        if (CreateProcessW(nullptr, c.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi)) { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
    } else removeTree(home);
    CoUninitialize();
    if (silent) std::printf("removed %s\n", utf8(home.wstring()).c_str());
    else MessageBoxW(nullptr, (std::wstring(kAppName) + T(L" was removed.", L" se quitó.")).c_str(), kAppName, MB_OK | MB_ICONINFORMATION);
    return 0;
}

// ---------------------------------------------------------------------------------------------------------------------------------
// The window: parchment, ink and a vermilion seal

static const COLORREF kPaper = RGB(236, 225, 199), kPaperDark = RGB(222, 205, 170), kInk = RGB(30, 27, 24), kInkSoft = RGB(92, 82, 70),
    kVermilion = RGB(178, 34, 34), kVermilionDark = RGB(140, 24, 24), kGold = RGB(196, 158, 76), kJade = RGB(52, 96, 70), kAmber = RGB(176, 112, 20);
static int gDpi = 96; static int S(int v) { return MulDiv(v, gDpi, 96); }
static RECT gButton, gClose; static bool gHoverButton = false, gHoverClose = false;
static std::wstring gStatus;

static bool hasFont(const wchar_t* face) {
    HDC dc = GetDC(nullptr); LOGFONTW lf{}; lf.lfCharSet = DEFAULT_CHARSET; wcsncpy(lf.lfFaceName, face, LF_FACESIZE - 1); bool found = false;
    EnumFontFamiliesExW(dc, &lf, [](const LOGFONTW*, const TEXTMETRICW*, DWORD, LPARAM l) -> int { *(bool*)l = true; return 0; }, (LPARAM)&found, 0);
    ReleaseDC(nullptr, dc); return found;
}
// A brush-like Chinese face: KaiTi when the Chinese supplemental fonts are there, else SimSun or YaHei, which every Windows 10 and 11 has
static const wchar_t* cjk() { static const wchar_t* f = [] { for (const wchar_t* x : {L"KaiTi", L"STKaiti", L"SimSun", L"Microsoft YaHei"}) if (hasFont(x)) return x; return L"SimSun"; }(); return f; }
static const wchar_t* serif() { static const wchar_t* f = hasFont(L"Palatino Linotype") ? L"Palatino Linotype" : L"Georgia"; return f; }
static HFONT font(int px, int weight, const wchar_t* face, bool italic = false) {
    return CreateFontW(-S(px), 0, 0, 0, weight, italic, 0, 0, DEFAULT_CHARSET, OUT_TT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, face);
}
static void text(HDC dc, const std::wstring& s, RECT r, HFONT f, COLORREF c, UINT fmt) { SelectObject(dc, f); SetTextColor(dc, c); DrawTextW(dc, s.c_str(), (int)s.size(), &r, fmt | DT_NOPREFIX); }
static void fill(HDC dc, RECT r, COLORREF c) { HBRUSH b = CreateSolidBrush(c); FillRect(dc, &r, b); DeleteObject(b); }
static void gradient(HDC dc, RECT r, COLORREF top, COLORREF bottom) {
    TRIVERTEX v[2] = {{r.left, r.top, (COLOR16)(GetRValue(top) << 8), (COLOR16)(GetGValue(top) << 8), (COLOR16)(GetBValue(top) << 8), 0},
                      {r.right, r.bottom, (COLOR16)(GetRValue(bottom) << 8), (COLOR16)(GetGValue(bottom) << 8), (COLOR16)(GetBValue(bottom) << 8), 0}};
    GRADIENT_RECT g{0, 1}; GradientFill(dc, v, 2, &g, 1, GRADIENT_FILL_RECT_V);
}
// A brush stroke: thick in the middle, tapering to points, with a dry, uneven edge.
static void brushStroke(HDC dc, int x0, int x1, int y, int thick, COLORREF c, unsigned seed) {
    std::vector<POINT> top, bottom; const int n = 48;
    for (int i = 0; i <= n; i++) {
        const double t = (double)i / n; const double jitter = 0.5 + 0.5 * std::sin(t * 17.0 + seed) * std::sin(t * 5.3 + seed * 0.7);
        const double w = thick * (t < 0.12 ? t / 0.12 : t > 0.8 ? (1 - t) / 0.2 : 1.0) * (0.85 + 0.15 * jitter);
        const int x = x0 + (int)((x1 - x0) * t), yy = y + (int)(thick * 0.25 * std::sin(t * 3.1));
        top.push_back({x, yy - (int)(w / 2)}); bottom.push_back({x, yy + (int)(w * 0.5 * (0.7 + 0.3 * jitter))});
    }
    std::vector<POINT> poly(top); poly.insert(poly.end(), bottom.rbegin(), bottom.rend());
    HBRUSH b = CreateSolidBrush(c); HPEN p = CreatePen(PS_SOLID, 1, c); SelectObject(dc, b); SelectObject(dc, p);
    Polygon(dc, poly.data(), (int)poly.size()); DeleteObject(b); DeleteObject(p);
}
static void seal(HDC dc, RECT r, const std::wstring& chars) { // a square vermilion seal with white characters, two per column, right to left
    fill(dc, r, kVermilion); RECT in = {r.left + S(4), r.top + S(4), r.right - S(4), r.bottom - S(4)};
    HPEN p = CreatePen(PS_SOLID, S(2), kPaper); SelectObject(dc, p); SelectObject(dc, GetStockObject(NULL_BRUSH)); Rectangle(dc, in.left, in.top, in.right, in.bottom); DeleteObject(p);
    HFONT f = font((r.bottom - r.top) * 96 / gDpi * 38 / 100, FW_BOLD, cjk());
    const int w = (in.right - in.left) / 2, h = (in.bottom - in.top) / 2;
    for (size_t i = 0; i < chars.size() && i < 4; i++) {
        const int col = (int)i / 2, row = (int)i % 2; RECT c = {in.right - (col + 1) * w, in.top + row * h, in.right - col * w, in.top + (row + 1) * h};
        text(dc, chars.substr(i, 1), c, f, kPaper, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    }
    DeleteObject(f);
}

static void paint(HWND w, HDC out) {
    RECT rc; GetClientRect(w, &rc); const int W = rc.right, H = rc.bottom;
    HDC dc = CreateCompatibleDC(out); HBITMAP bmp = CreateCompatibleBitmap(out, W, H); SelectObject(dc, bmp); SetBkMode(dc, TRANSPARENT);
    std::vector<Step> steps; double progress; std::wstring progressText; bool running, finished, failed; std::wstring error; fs::path launch;
    { std::lock_guard<std::mutex> l(gModel.m); steps = gModel.steps; progress = gModel.progress; progressText = gModel.progressText; running = gModel.running; finished = gModel.finished; failed = gModel.failed; error = gModel.error; launch = gModel.launch; }

    gradient(dc, rc, kPaper, kPaperDark);
    // the mountains of an ink painting, faint, behind everything
    for (int layer = 0; layer < 2; layer++) {
        const COLORREF c = layer ? RGB(214, 198, 166) : RGB(224, 210, 181); std::vector<POINT> m{{0, H}}; unsigned seed = 7 + layer * 31;
        for (int x = 0; x <= W; x += S(8)) { seed = seed * 1103515245 + 12345; const double t = (double)x / W;
            m.push_back({x, H - S(60 + layer * 20) - (int)(S(70 - layer * 25) * std::fabs(std::sin(t * (5 + layer * 3) + layer))) - (int)((seed >> 16) % S(6))}); }
        m.push_back({W, H}); HBRUSH b = CreateSolidBrush(c); HPEN p = CreatePen(PS_SOLID, 1, c); SelectObject(dc, b); SelectObject(dc, p); Polygon(dc, m.data(), (int)m.size()); DeleteObject(b); DeleteObject(p);
    }
    // frame
    HPEN frame = CreatePen(PS_SOLID, S(2), kInk); SelectObject(dc, frame); SelectObject(dc, GetStockObject(NULL_BRUSH)); Rectangle(dc, S(1), S(1), W - S(1), H - S(1)); DeleteObject(frame);
    HPEN inner = CreatePen(PS_SOLID, 1, kGold); SelectObject(dc, inner); Rectangle(dc, S(7), S(7), W - S(7), H - S(7)); DeleteObject(inner);

    // the great 兵 ("soldier", "war") on the left
    HFONT big = font(150, FW_NORMAL, cjk()); RECT bigR = {S(18), S(26), S(190), S(220)}; text(dc, L"兵", bigR, big, RGB(216, 200, 168), DT_CENTER | DT_TOP | DT_SINGLELINE); DeleteObject(big);
    // title
    HFONT title = font(31, FW_BOLD, serif()), sub = font(17, FW_NORMAL, serif(), true), cn = font(22, FW_NORMAL, cjk());
    HFONT kicker = font(15, FW_BOLD, serif());
    text(dc, L"K E N S H I", {S(152), S(26), W - S(150), S(44)}, kicker, kVermilionDark, DT_LEFT | DT_SINGLELINE); DeleteObject(kicker);
    text(dc, L"ART OF WAR ONLINE", {S(150), S(42), W - S(130), S(80)}, title, kInk, DT_LEFT | DT_SINGLELINE);
    text(dc, L"孫子兵法", {S(152), S(78), W - S(150), S(102)}, cn, kVermilionDark, DT_LEFT | DT_SINGLELINE);
    text(dc, L"Warring States of the Great Desert", {S(152), S(102), W - S(130), S(126)}, sub, kInkSoft, DT_LEFT | DT_SINGLELINE);
    brushStroke(dc, S(146), W - S(150), S(136), S(7), kInk, 42);
    // the Meitou seal (名刀, "famous blade") and its line
    seal(dc, {W - S(122), S(30), W - S(42), S(110)}, L"名刀");
    HFONT small = font(12, FW_NORMAL, serif(), true), smallB = font(13, FW_BOLD, serif());
    text(dc, L"powered by", {W - S(140), S(114), W - S(24), S(130)}, small, kInkSoft, DT_CENTER | DT_SINGLELINE);
    text(dc, L"MEITOU", {W - S(140), S(128), W - S(24), S(146)}, smallB, kVermilionDark, DT_CENTER | DT_SINGLELINE);
    // close
    gClose = {W - S(34), S(10), W - S(12), S(30)}; HFONT x = font(16, FW_BOLD, L"Segoe UI");
    text(dc, L"✕", gClose, x, gHoverClose ? kVermilion : kInkSoft, DT_CENTER | DT_VCENTER | DT_SINGLELINE); DeleteObject(x);

    // the steps, like orders on a scroll
    HFONT row = font(15, FW_SEMIBOLD, serif()), detail = font(13, FW_NORMAL, L"Segoe UI"), mark = font(16, FW_BOLD, L"Segoe UI Symbol");
    int y = S(158);
    for (size_t i = 0; i < steps.size(); i++) {
        const Step& s = steps[i];
        static const wchar_t* glyph[] = {L"○", L"◐", L"✓", L"!", L"✗", L"–"}; const COLORREF col[] = {kInkSoft, kVermilion, kJade, kAmber, kVermilion, kInkSoft};
        const wchar_t* numerals[] = {L"一", L"二", L"三", L"四", L"五", L"六", L"七", L"八"};
        text(dc, numerals[i % 8], {S(40), y, S(66), y + S(22)}, cn, kInkSoft, DT_LEFT | DT_SINGLELINE);
        text(dc, glyph[(int)s.state], {S(68), y, S(90), y + S(22)}, mark, col[(int)s.state], DT_CENTER | DT_SINGLELINE);
        text(dc, s.title, {S(96), y + S(2), S(300), y + S(22)}, row, s.state == St::Waiting ? kInkSoft : kInk, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS);
        text(dc, s.detail, {S(300), y + S(3), W - S(36), y + S(22)}, detail, s.state == St::Failed ? kVermilion : s.state == St::Warn ? kAmber : kInkSoft, DT_LEFT | DT_SINGLELINE | DT_PATH_ELLIPSIS);
        y += S(26);
    }
    // progress: an ink line filled with vermilion
    const int py = H - S(104);
    if (running && !progressText.empty()) {
        RECT track = {S(40), py, W - S(40), py + S(6)}; fill(dc, track, RGB(205, 188, 152));
        if (progress >= 0) { RECT f = track; f.right = f.left + (int)((track.right - track.left) * std::min(1.0, progress)); fill(dc, f, kVermilion); }
        else { const int span = (track.right - track.left) / 4, off = (int)(GetTickCount() / 4 % (track.right - track.left + span)) - span; RECT f = {std::max(track.left, track.left + off), track.top, std::min(track.right, track.left + off + span), track.bottom}; if (f.right > f.left) fill(dc, f, kVermilion); }
        text(dc, progressText, {S(40), py + S(8), W - S(40), py + S(26)}, detail, kInkSoft, DT_LEFT | DT_SINGLELINE);
    } else if (failed) {
        text(dc, error, {S(40), py - S(8), W - S(40), py + S(30)}, detail, kVermilion, DT_LEFT | DT_WORDBREAK | DT_END_ELLIPSIS);
    } else if (finished && std::any_of(steps.begin(), steps.end(), [](const Step& s) { return s.state == St::Warn; })) {
        std::wstring warn; for (auto& s : steps) if (s.state == St::Warn) warn += s.title + L": " + s.detail + L"\n";
        text(dc, warn, {S(40), py - S(12), W - S(40), py + S(32)}, detail, kAmber, DT_LEFT | DT_WORDBREAK | DT_END_ELLIPSIS);
    } else if (finished) {
        text(dc, launch.empty() ? T(L"Meitou is ready. The war table client will be added when it is published.", L"Meitou está listo. El cliente de la mesa se añadirá cuando se publique.")
                                : T(L"All is in order. The generals await.", L"Todo en orden. Los generales esperan."), {S(40), py - S(4), W - S(40), py + S(20)}, row, kJade, DT_LEFT | DT_SINGLELINE);
    }
    // the button: a vermilion tablet with a gold edge
    gButton = {W / 2 - S(160), H - S(66), W / 2 + S(160), H - S(24)};
    const std::wstring label = running ? T(L"INSTALLING…", L"INSTALANDO…") : finished ? (launch.empty() ? T(L"CLOSE", L"CERRAR") : T(L"TO THE WAR TABLE", L"A LA MESA DE GUERRA"))
                             : failed ? T(L"TRY AGAIN", L"REINTENTAR") : T(L"INSTALL", L"INSTALAR");
    const std::wstring hanzi = running ? L"安裝中" : finished ? (launch.empty() ? L"關" : L"出征") : failed ? L"再試" : L"安裝";
    fill(dc, gButton, running ? RGB(150, 110, 100) : gHoverButton ? kVermilionDark : kVermilion);
    HPEN g = CreatePen(PS_SOLID, S(2), kGold); SelectObject(dc, g); SelectObject(dc, GetStockObject(NULL_BRUSH)); Rectangle(dc, gButton.left + S(3), gButton.top + S(3), gButton.right - S(3), gButton.bottom - S(3)); DeleteObject(g);
    { HFONT bf = font(17, FW_BOLD, serif()), bc = font(19, FW_BOLD, cjk()); SIZE a, b; const std::wstring gap = L"   ";
      SelectObject(dc, bf); GetTextExtentPoint32W(dc, (label + gap).c_str(), (int)(label.size() + gap.size()), &a); SelectObject(dc, bc); GetTextExtentPoint32W(dc, hanzi.c_str(), (int)hanzi.size(), &b);
      RECT r = gButton; r.left = (gButton.left + gButton.right - a.cx - b.cx) / 2; text(dc, label, r, bf, kPaper, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
      r.left += a.cx; text(dc, hanzi, r, bc, kGold, DT_LEFT | DT_VCENTER | DT_SINGLELINE); DeleteObject(bf); DeleteObject(bc); }
    // footer
    text(dc, L"Powered by Meitou  ·  github.com/VlcekM/MeitouClient", {S(16), H - S(20), W / 2, H - S(6)}, small, kInkSoft, DT_LEFT | DT_SINGLELINE);
    text(dc, T(L"Your own Kenshi is required. Nothing in it is changed.", L"Hace falta tu propio Kenshi. No se modifica nada en él."), {W / 2, H - S(20), W - S(16), H - S(6)}, small, kInkSoft, DT_RIGHT | DT_SINGLELINE);

    for (HFONT f : {title, sub, cn, small, smallB, row, detail, mark}) DeleteObject(f);
    BitBlt(out, 0, 0, W, H, dc, 0, 0, SRCCOPY); DeleteObject(bmp); DeleteDC(dc);
}

static void resetSteps() {
    std::lock_guard<std::mutex> l(gModel.m);
    gModel.steps = {{T(L"Windows", L"Windows")}, {L"Kenshi"}, {T(L"Graphics (Vulkan)", L"Gráficos (Vulkan)")}, {L"Meitou"}, {L".NET"},
                    {T(L"War table client", L"Cliente de la mesa")}, {T(L"Shortcuts", L"Accesos directos")}};
    gModel.progress = -1; gModel.progressText.clear(); gModel.finished = gModel.failed = false; gModel.error.clear(); gModel.launch.clear();
}
static void start() { { std::lock_guard<std::mutex> l(gModel.m); if (gModel.running) return; } resetSteps(); { std::lock_guard<std::mutex> l(gModel.m); gModel.running = true; } std::thread(installAll).detach(); }
static void launchClient() {
    fs::path exe, dir; { std::lock_guard<std::mutex> l(gModel.m); exe = gModel.launch; dir = gModel.launchDir; }
    if (!exe.empty()) ShellExecuteW(nullptr, L"open", exe.c_str(), nullptr, dir.c_str(), SW_SHOWNORMAL);
}

static LRESULT CALLBACK proc(HWND w, UINT m, WPARAM wp, LPARAM lp) {
    switch (m) {
        case WM_APP: InvalidateRect(w, nullptr, FALSE); return 0;
        case WM_PICK: *(fs::path*)lp = pickFolder(w); return 0;
        case WM_TIMER: { std::lock_guard<std::mutex> l(gModel.m); if (gModel.running) InvalidateRect(w, nullptr, FALSE); return 0; }
        case WM_ERASEBKGND: return 1;
        case WM_PAINT: { PAINTSTRUCT ps; HDC dc = BeginPaint(w, &ps); paint(w, dc); EndPaint(w, &ps); return 0; }
        case WM_NCHITTEST: {
            POINT p = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)}; ScreenToClient(w, &p);
            if (PtInRect(&gButton, p) || PtInRect(&gClose, p)) return HTCLIENT;
            return p.y < S(150) ? HTCAPTION : HTCLIENT; // drag by the title
        }
        case WM_MOUSEMOVE: {
            POINT p = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)}; const bool b = PtInRect(&gButton, p), c = PtInRect(&gClose, p);
            if (b != gHoverButton || c != gHoverClose) { gHoverButton = b; gHoverClose = c; InvalidateRect(w, nullptr, FALSE); }
            SetCursor(LoadCursor(nullptr, b || c ? IDC_HAND : IDC_ARROW));
            TRACKMOUSEEVENT t{sizeof(t), TME_LEAVE, w, 0}; TrackMouseEvent(&t); return 0;
        }
        case WM_MOUSELEAVE: gHoverButton = gHoverClose = false; InvalidateRect(w, nullptr, FALSE); return 0;
        case WM_SETCURSOR: if (LOWORD(lp) == HTCLIENT) return TRUE; break;
        case WM_LBUTTONUP: {
            POINT p = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
            if (PtInRect(&gClose, p)) { SendMessageW(w, WM_CLOSE, 0, 0); return 0; }
            if (!PtInRect(&gButton, p)) return 0;
            bool running, finished; { std::lock_guard<std::mutex> l(gModel.m); running = gModel.running; finished = gModel.finished; }
            if (running) return 0;
            if (finished) { launchClient(); DestroyWindow(w); } else start();
            return 0;
        }
        case WM_KEYDOWN: if (wp == VK_ESCAPE) SendMessageW(w, WM_CLOSE, 0, 0); else if (wp == VK_RETURN) SendMessageW(w, WM_LBUTTONUP, 0, MAKELPARAM((gButton.left + gButton.right) / 2, (gButton.top + gButton.bottom) / 2)); return 0;
        case WM_CLOSE: {
            bool running; { std::lock_guard<std::mutex> l(gModel.m); running = gModel.running; }
            if (running && MessageBoxW(w, T(L"Stop the installation?", L"¿Detener la instalación?").c_str(), kAppName, MB_YESNO | MB_ICONQUESTION) != IDYES) return 0;
            gCancel = true; DestroyWindow(w); return 0;
        }
        case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(w, m, wp, lp);
}

int WINAPI wWinMain(HINSTANCE inst, HINSTANCE, PWSTR, int show) {
    int argc = 0; wchar_t** argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    bool uninstall = false, noLaunch = false;
    for (int i = 1; i < argc; i++) {
        const std::wstring a = argv[i];
        if (a == L"--silent") gSilent = gSilentLog = true; else if (a == L"--uninstall") uninstall = true; else if (a == L"--no-launch") noLaunch = true;
        else if (a == L"--kenshi" && i + 1 < argc) gKenshiArg = argv[++i];
    }
    if (gSilent && AttachConsole(ATTACH_PARENT_PROCESS)) { std::freopen("CONOUT$", "w", stdout); }
    if (uninstall) return uninstallAll(gSilent);
    if (gSilent) {
        resetSteps(); gModel.running = true; installAll();
        if (gModel.failed) { std::printf("FAILED: %s\n", utf8(gModel.error).c_str()); return 1; }
        if (!noLaunch) launchClient();
        std::printf("installed in %s\n", utf8(homeDir().wstring()).c_str()); return 0;
    }
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    HDC screen = GetDC(nullptr); gDpi = GetDeviceCaps(screen, LOGPIXELSX); ReleaseDC(nullptr, screen);
    resetSteps();
    WNDCLASSEXW c{sizeof(c)}; c.lpfnWndProc = proc; c.hInstance = inst; c.hCursor = LoadCursor(nullptr, IDC_ARROW); c.lpszClassName = L"AowSetup";
    c.hIcon = LoadIconW(inst, MAKEINTRESOURCEW(IDI_APP)); c.hIconSm = c.hIcon; c.style = CS_DROPSHADOW; RegisterClassExW(&c);
    const int W = S(720), H = S(480); RECT work; SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
    gWnd = CreateWindowExW(WS_EX_APPWINDOW, c.lpszClassName, (std::wstring(kAppName) + L" Setup").c_str(), WS_POPUP | WS_MINIMIZEBOX | WS_SYSMENU,
                           work.left + (work.right - work.left - W) / 2, work.top + (work.bottom - work.top - H) / 2, W, H, nullptr, nullptr, inst, nullptr);
    SetTimer(gWnd, 1, 40, nullptr); ShowWindow(gWnd, show); UpdateWindow(gWnd);
    MSG msg; while (GetMessageW(&msg, nullptr, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    gCancel = true; CoUninitialize(); return 0;
}
