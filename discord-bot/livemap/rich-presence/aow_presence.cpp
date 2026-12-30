// Art of War - Live Map: Rich Presence para el perfil de Discord del jugador.
// Habla con el cliente de Discord de escritorio por IPC (sin librerias de Discord).
// Compilar (Linux/macOS): g++ -std=c++17 aow_presence.cpp -lcurl -o aow_presence
// Variables: AOW_API (URL base de la API, defecto http://127.0.0.1:4010)
//            AOW_INTERVAL_S (segundos entre actualizaciones, defecto 15; Discord limita a 1 cada 15 s)
#include <curl/curl.h>
#include <nlohmann/json.hpp>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <iostream>
#include <string>
#include <thread>
#include <ctime>
#include <vector>
#ifdef _WIN32
#include <windows.h>
#else
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>
#endif

using json = nlohmann::json;

// Both come from the environment (AOW_CLIENT_ID: Discord application id; AOW_MAP_URL: link to the live-map channel).
static const char* env_or(const char* name, const char* fallback) { const char* v = std::getenv(name); return (v && *v) ? v : fallback; }
static const char* CLIENT_ID = env_or("AOW_CLIENT_ID", "");
static const char* MAP_URL = env_or("AOW_MAP_URL", "");

// ---------- IPC con Discord ----------
struct Ipc {
#ifdef _WIN32
    HANDLE h = INVALID_HANDLE_VALUE;
    bool isOpen() const { return h != INVALID_HANDLE_VALUE; }
    void close() { if (isOpen()) { CloseHandle(h); h = INVALID_HANDLE_VALUE; } }
    bool writeAll(const void* p, size_t n) {
        DWORD w = 0; return WriteFile(h, p, (DWORD)n, &w, nullptr) && w == n;
    }
    bool readAll(void* p, size_t n) {
        char* c = (char*)p;
        while (n) { DWORD r = 0; if (!ReadFile(h, c, (DWORD)n, &r, nullptr) || !r) return false; c += r; n -= r; }
        return true;
    }
    bool open() {
        for (int i = 0; i < 10; i++) {
            std::string path = "\\\\.\\pipe\\discord-ipc-" + std::to_string(i);
            h = CreateFileA(path.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
            if (isOpen()) return true;
        }
        return false;
    }
#else
    int fd = -1;
    bool isOpen() const { return fd >= 0; }
    void close() { if (fd >= 0) { ::close(fd); fd = -1; } }
    bool writeAll(const void* p, size_t n) {
        const char* c = (const char*)p;
        while (n) { ssize_t w = ::write(fd, c, n); if (w <= 0) return false; c += w; n -= w; }
        return true;
    }
    bool readAll(void* p, size_t n) {
        char* c = (char*)p;
        while (n) { ssize_t r = ::read(fd, c, n); if (r <= 0) return false; c += r; n -= r; }
        return true;
    }
    bool open() {
        std::vector<std::string> dirs;
        for (const char* v : {"XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP"})
            if (const char* d = std::getenv(v)) {
                dirs.push_back(d);
                dirs.push_back(std::string(d) + "/snap.discord");              // Snap
                dirs.push_back(std::string(d) + "/app/com.discordapp.Discord"); // Flatpak
            }
        dirs.push_back("/tmp");
        for (const auto& dir : dirs)
            for (int i = 0; i < 10; i++) {
                fd = ::socket(AF_UNIX, SOCK_STREAM, 0);
                sockaddr_un addr{}; addr.sun_family = AF_UNIX;
                std::string path = dir + "/discord-ipc-" + std::to_string(i);
                std::strncpy(addr.sun_path, path.c_str(), sizeof(addr.sun_path) - 1);
                if (::connect(fd, (sockaddr*)&addr, sizeof(addr)) == 0) return true;
                ::close(fd); fd = -1;
            }
        return false;
    }
#endif
    // Trama: opcode (u32 little-endian) + longitud (u32) + JSON
    bool send(uint32_t op, const json& body) {
        std::string s = body.dump();
        uint32_t head[2] = {op, (uint32_t)s.size()};
        return writeAll(head, 8) && writeAll(s.data(), s.size());
    }
    bool recv(uint32_t& op, json& body) {
        uint32_t head[2];
        if (!readAll(head, 8)) return false;
        std::string s(head[1], '\0');
        if (head[1] && !readAll(s.data(), head[1])) return false;
        op = head[0];
        body = json::parse(s, nullptr, false);
        return true;
    }
};

// ---------- API del mapa ----------
static size_t onData(void* c, size_t sz, size_t n, std::string* out) { out->append((char*)c, sz * n); return sz * n; }

static json fetchFactions(const std::string& base) {
    CURL* curl = curl_easy_init();
    std::string body;
    if (!curl) return json();
    curl_easy_setopt(curl, CURLOPT_URL, (base + "/api/livemap/factions").c_str());
    curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, onData);
    curl_easy_setopt(curl, CURLOPT_WRITEDATA, &body);
    curl_easy_setopt(curl, CURLOPT_TIMEOUT, 8L);
    CURLcode rc = curl_easy_perform(curl);
    curl_easy_cleanup(curl);
    return rc == CURLE_OK ? json::parse(body, nullptr, false) : json();
}

static json buildActivity(const json& d, long startEpoch) {
    json a = {
        {"timestamps", {{"start", startEpoch}}},
        {"assets", {{"large_image", "live_map"}, {"large_text", "Art of War: mapa politico en vivo"}}},
        {"buttons", json::array({{{"label", "Ver mapa en vivo"}, {"url", MAP_URL}}})}};
    if (d.is_object() && d.contains("factions") && !d["factions"].empty()) {
        const auto& lead = d["factions"][0];
        int wars = d.value("summary", json::object()).value("active_wars", 0);
        bool sample = d.value("sample", false);
        a["details"] = sample ? std::string("Mapa en vivo (datos de muestra)")
                              : "Mapa en vivo - " + d.value("season", std::string("?")) + ", tick " + std::to_string(d.value("tick", 0L));
        a["state"] = "Lidera " + lead.value("name", std::string("?")) + " (" +
                     std::to_string(lead.value("territory_control", 0)) + "%) - " + std::to_string(wars) + " guerras";
    } else {
        a["details"] = "Mapa en vivo";
        a["state"] = "Servidor sin respuesta";
    }
    return a;
}

int main() {
    const char* apiEnv = std::getenv("AOW_API");
    const char* ivEnv = std::getenv("AOW_INTERVAL_S");
    std::string api = apiEnv ? apiEnv : "http://127.0.0.1:4010";
    int interval = ivEnv ? std::atoi(ivEnv) : 15;
    if (interval < 15) interval = 15;   // Discord allows one update per 15 s; 0 or garbage would spin
    if (!*CLIENT_ID) { std::cerr << "AOW_CLIENT_ID is not set (Discord application id)\n"; return 1; }
    long startEpoch = (long)std::time(nullptr);
    int nonce = 0;
#ifdef _WIN32
    long pid = (long)GetCurrentProcessId();
#else
    long pid = (long)getpid();
#endif
    curl_global_init(CURL_GLOBAL_DEFAULT);

    while (true) {
        Ipc ipc;
        if (!ipc.open()) { std::cerr << "Discord no esta abierto; reintento en 5 s\n"; std::this_thread::sleep_for(std::chrono::seconds(5)); continue; }
        uint32_t op; json reply;
        if (!ipc.send(0, {{"v", 1}, {"client_id", CLIENT_ID}}) || !ipc.recv(op, reply)) { ipc.close(); continue; }
        std::cerr << "Conectado a Discord\n";
        while (true) {
            json msg = {{"cmd", "SET_ACTIVITY"}, {"nonce", std::to_string(++nonce)},
                        {"args", {{"pid", pid}, {"activity", buildActivity(fetchFactions(api), startEpoch)}}}};
            if (!ipc.send(1, msg) || !ipc.recv(op, reply)) break;   // Discord se cerro: reconectar
            std::this_thread::sleep_for(std::chrono::seconds(interval));
        }
        ipc.close();
        std::cerr << "Conexion perdida; reconectando\n";
    }
}
