#include <dpp/dpp.h>
#include <iostream>
#include <cstdlib>
#include <curl/curl.h>
#include <nlohmann/json.hpp>
#include <thread>
#include <chrono>
#include <queue>
#include <mutex>
#include <ctime>
#include <iomanip>
#include <sstream>

using json = nlohmann::json;

// ============ CONFIGURATION ============
const std::string API_BASE = "http://127.0.0.1:4010"; // Local API server
const std::string TAILSCALE_API = ""; // public base URL of the API, if any (see LIVEMAP_PUBLIC_URL in the README)
const std::string BOT_TOKEN = ""; // Set via environment variable
// Unset, empty or non-numeric LIVE_MAP_CHANNEL_ID gives 0 (main() then refuses to start); std::stoull would throw during static init.
static dpp::snowflake channel_from_env() {
    const char* v = std::getenv("LIVE_MAP_CHANNEL_ID");
    if (!v || !*v) return 0;
    char* end = nullptr;
    unsigned long long n = std::strtoull(v, &end, 10);
    return (end && *end == '\0') ? dpp::snowflake(n) : dpp::snowflake(0);
}
const dpp::snowflake LIVE_MAP_CHANNEL_ID = channel_from_env();
const int UPDATE_INTERVAL_SECONDS = 5;
const int MAX_RETRIES = 3;

// ============ LOGGING ============
class Logger {
public:
    static void info(const std::string& msg) {
        std::cout << "[" << getTimestamp() << "] [INFO] " << msg << std::endl;
    }

    static void error(const std::string& msg) {
        std::cerr << "[" << getTimestamp() << "] [ERROR] " << msg << std::endl;
    }

    static void debug(const std::string& msg) {
        std::cout << "[" << getTimestamp() << "] [DEBUG] " << msg << std::endl;
    }

private:
    static std::string getTimestamp() {
        auto now = std::time(nullptr);
        auto tm = *std::localtime(&now);
        std::ostringstream oss;
        oss << std::put_time(&tm, "%Y-%m-%d %H:%M:%S");
        return oss.str();
    }
};

// ============ API CLIENT ============
class KenshiAPIClient {
private:
    std::string apiBase;
    std::string apiKey;
    int retryCount = 0;

    static size_t WriteCallback(void* contents, size_t size, size_t nmemb, std::string* s) {
        s->append((char*)contents, size * nmemb);
        return size * nmemb;
    }

public:
    KenshiAPIClient(const std::string& base, const std::string& key = "")
        : apiBase(base), apiKey(key) {}

    json getFactionsData() {
        return makeRequest("/api/livemap/factions");
    }

    json getBattleEvents(int limit = 10) {
        json r = makeRequest("/api/livemap/events?limit=" + std::to_string(limit));
        return r.contains("data") ? r["data"] : json::array();
    }

    json getMapData() {
        return makeRequest("/api/livemap/status");
    }

public:
    std::string getMapPng() {
        std::string body;
        long status = 0;
        CURL* curl = curl_easy_init();
        if (!curl) return body;
        curl_easy_setopt(curl, CURLOPT_URL, (apiBase + "/api/map/png").c_str());
        curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
        curl_easy_setopt(curl, CURLOPT_WRITEDATA, &body);
        curl_easy_setopt(curl, CURLOPT_TIMEOUT, 10L);
        CURLcode res = curl_easy_perform(curl);
        curl_easy_getinfo(curl, CURLINFO_RESPONSE_CODE, &status);
        curl_easy_cleanup(curl);
        return (res == CURLE_OK && status == 200) ? body : std::string();
    }

private:
    json makeRequest(const std::string& endpoint, int attempt = 1) {
        CURL* curl = curl_easy_init();
        std::string readBuffer;
        json result;

        if (!curl) {
            Logger::error("CURL initialization failed");
            return result;
        }

        try {
            std::string url = apiBase + endpoint;
            struct curl_slist* headers = NULL;

            if (!apiKey.empty()) {
                headers = curl_slist_append(headers, ("X-API-Key: " + apiKey).c_str());
            }
            headers = curl_slist_append(headers, "Content-Type: application/json");

            curl_easy_setopt(curl, CURLOPT_URL, url.c_str());
            curl_easy_setopt(curl, CURLOPT_HTTPHEADER, headers);
            curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
            curl_easy_setopt(curl, CURLOPT_WRITEDATA, &readBuffer);
            curl_easy_setopt(curl, CURLOPT_TIMEOUT, 10L);
            curl_easy_setopt(curl, CURLOPT_CONNECTTIMEOUT, 5L);

            CURLcode res = curl_easy_perform(curl);

            if (res != CURLE_OK) {
                Logger::error("CURL Error (" + std::to_string(attempt) + "/" +
                            std::to_string(MAX_RETRIES) + "): " + curl_easy_strerror(res));

                curl_slist_free_all(headers);
                curl_easy_cleanup(curl);

                if (attempt < MAX_RETRIES) {
                    std::this_thread::sleep_for(std::chrono::seconds(2));
                    return makeRequest(endpoint, attempt + 1);
                }
                return result;
            }

            if (!readBuffer.empty()) {
                result = json::parse(readBuffer);
            }

            curl_slist_free_all(headers);

        } catch (const std::exception& e) {
            Logger::error("Parse error: " + std::string(e.what()));
        }

        curl_easy_cleanup(curl);
        return result;
    }
};

// ============ MAP STATE MANAGER ============
struct MapState {
    dpp::snowflake messageID;
    json factionData;
    json battleEvents;
    std::time_t lastUpdate = 0;
    int updateCount = 0;
    std::mutex stateMutex;
};

MapState globalMapState;
KenshiAPIClient apiClient(API_BASE);

// ============ EMBED GENERATOR ============
dpp::embed generateLiveMapEmbed(const json& factionData, const json& events) {
    dpp::embed embed;
    embed.set_title("KENSHI LIVE MAP - Batallas en Tiempo Real");
    embed.set_color(0xFF0000);
    std::string desc = "Servidor Art of War";
    if (factionData.contains("season")) desc += " | " + factionData["season"].get<std::string>();
    if (factionData.contains("tick")) desc += " | tick " + std::to_string(factionData["tick"].get<long>());
    if (factionData.contains("online_players")) desc += " | " + std::to_string(factionData["online_players"].get<int>()) + " en línea";
    embed.set_description(desc);

    // Top 3 Factions
    if (factionData.contains("factions") && factionData["factions"].is_array()) {
        std::string factionStatus = "";
        int count = 0;

        for (auto& faction : factionData["factions"]) {
            if (count++ < 5) {
                std::string name = faction.value("name", "Unknown");
                int control = faction.value("territory_control", 0);
                int military = faction.value("military_strength", 0);
                int morale = faction.value("morale", 50);

                std::string mark = faction.value("status", "") == "at_war" ? "🔴 " : "";
                factionStatus += mark + "**" + name + "** — " + std::to_string(control) + "% · ⚔️ " +
                                 std::to_string(military) + " · 💚 " + std::to_string(morale) + "%\n";
            }
        }

        if (!factionStatus.empty()) {
            embed.add_field("Facciones por territorio (Top 5)", factionStatus);
        }
    }

    // Battle Status
    if (events.is_array() && events.size() > 0) {
        std::string battleInfo = "🔴 **CONFLICTOS ACTIVOS:**\n\n";

        for (size_t i = 0; i < std::min(size_t(3), events.size()); i++) {
            if (events[i].contains("title")) {
                battleInfo += "⚔️ " + events[i]["title"].get<std::string>() + "\n";
                if (events[i].contains("description")) {
                    battleInfo += "   " + events[i]["description"].get<std::string>() + "\n";
                }
                battleInfo += "\n";
            }
        }

        embed.add_field("Batallas", battleInfo, false);
    } else {
        embed.add_field("Batallas", "✅ **Paz** - No hay conflictos activos", false);
    }

    // Statistics
    if (factionData.contains("summary")) {
        auto summary = factionData["summary"];
        std::string stats = "";
        stats += "**Facciones Totales:** " + std::to_string(summary.value("total_factions", 0)) + "\n";
        stats += "**Guerras Activas:** " + std::to_string(summary.value("active_wars", 0)) + "\n";
        stats += "**Tratados:** " + std::to_string(summary.value("active_alliances", 0)) + "\n";
        stats += "**Ciudades:** " + std::to_string(summary.value("total_cities", 0)) + "\n";

        embed.add_field("Estadísticas Globales", stats, true);
    }

    // Update info
    auto now = std::time(nullptr);
    auto tm = *std::localtime(&now);
    std::ostringstream oss;
    oss << std::put_time(&tm, "%H:%M:%S");

    embed.set_footer(dpp::embed_footer()
        .set_text("Actualizado: " + oss.str() + (factionData.value("sample", false) ? " | DATOS DE MUESTRA (servidor estratégico sin respuesta)" : " | Datos en vivo")));

    return embed;
}

// ============ UPDATE FUNCTION ============
void updateLiveMap(dpp::cluster& bot) {
    try {
        Logger::debug("Fetching faction data...");
        json factionData = apiClient.getFactionsData();
        json battleEvents = apiClient.getBattleEvents(5);

        if (factionData.empty()) {
            Logger::error("No faction data received");
            return;
        }

        Logger::debug("Generating embed...");
        dpp::embed embed = generateLiveMapEmbed(factionData, battleEvents);

        // Solo editar cuando cambian los datos
        static std::string lastSnapshot;
        std::string snapshot = factionData.dump() + battleEvents.dump();
        if (snapshot == lastSnapshot) return;

        std::string png = apiClient.getMapPng();
        if (!png.empty()) embed.set_image("attachment://kenshi-map.png");

        // Create message with buttons
        dpp::message msg(LIVE_MAP_CHANNEL_ID, embed);

        // Interactive buttons
        dpp::component actionRow;
        actionRow.type = dpp::cot_action_row;

        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("refresh_kenshi_map")
            .set_label("🔄 Actualizar")
            .set_style(dpp::cos_primary));

        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("show_factions")
            .set_label("👥 Facciones")
            .set_style(dpp::cos_secondary));

        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("show_battles")
            .set_label("⚔️ Batallas")
            .set_style(dpp::cos_danger));

        msg.add_component(actionRow);
        if (!png.empty()) msg.add_file("kenshi-map.png", png);

        {
            std::lock_guard<std::mutex> lock(globalMapState.stateMutex);

            if (globalMapState.messageID.empty()) {
                Logger::info("Creating new live map message...");
                bot.message_create(msg, [](const dpp::confirmation_callback_t& callback) {
                    if (callback.is_error()) {
                        Logger::error("Failed to create message: " + callback.get_error().message);
                    } else {
                        globalMapState.messageID = callback.get<dpp::message>().id;
                        Logger::info("Message created: " + std::to_string(globalMapState.messageID));
                    }
                });
            } else {
                msg.id = globalMapState.messageID;
                Logger::debug("Updating message: " + std::to_string(globalMapState.messageID));
                bot.message_edit(msg, [](const dpp::confirmation_callback_t& callback) {
                    if (callback.is_error()) {
                        Logger::error("Failed to update message: " + callback.get_error().message);
                    } else {
                        globalMapState.updateCount++;
                        Logger::debug("Update #" + std::to_string(globalMapState.updateCount));
                    }
                });
            }

            lastSnapshot = snapshot;
            globalMapState.factionData = factionData;
            globalMapState.battleEvents = battleEvents;
            globalMapState.lastUpdate = std::time(nullptr);
        }

    } catch (const std::exception& e) {
        Logger::error("Update error: " + std::string(e.what()));
    }
}

// ============ UPDATE LOOP ============
void liveMapUpdateLoop(dpp::cluster& bot) {
    Logger::info("Live Map Update Loop Started - Interval: " +
                std::to_string(UPDATE_INTERVAL_SECONDS) + " seconds");

    int loopCount = 0;
    while (true) {
        try {
            std::this_thread::sleep_for(std::chrono::seconds(UPDATE_INTERVAL_SECONDS));
            loopCount++;
            Logger::debug("Update cycle #" + std::to_string(loopCount));
            updateLiveMap(bot);
        } catch (const std::exception& e) {
            Logger::error("Loop exception: " + std::string(e.what()));
        }
    }
}

// ============ BUTTON HANDLERS ============
void setupButtonHandlers(dpp::cluster& bot) {
    bot.on_button_click([&bot](const dpp::button_click_t& event) {
        if (event.custom_id == "refresh_kenshi_map") {
            event.reply(dpp::message("Mapa actualizado").set_flags(dpp::m_ephemeral));
            updateLiveMap(bot);
        }
        else if (event.custom_id == "show_factions") {
            json factionData = apiClient.getFactionsData();
            dpp::embed embed;
            embed.set_title("Detalles de Facciones");
            embed.set_color(0x0099FF);

            if (factionData.contains("factions")) {
                for (auto& faction : factionData["factions"]) {
                    std::string name = faction["name"].get<std::string>();
                    std::string details = "";
                    details += "**Lider:** " + faction["leader"].get<std::string>() + "\n";
                    details += "**Territorio:** " + std::to_string(faction["territory_control"].get<int>()) + "%\n";
                    details += "**Militar:** " + std::to_string(faction["military_strength"].get<int>()) + "\n";
                    details += "**Moral:** " + std::to_string(faction["morale"].get<int>()) + "%\n";
                    details += "**Tesorería:** " + std::to_string(faction["treasury"].get<int>()) + "g";

                    embed.add_field(name, details, false);
                }
            }

            event.reply(dpp::message(event.command.channel_id, embed).set_flags(dpp::m_ephemeral));
        }
        else if (event.custom_id == "show_battles") {
            json events = apiClient.getBattleEvents(10);
            dpp::embed embed;
            embed.set_title("Historial de Batallas");
            embed.set_color(0xFF6600);

            if (events.is_array()) {
                for (size_t i = 0; i < std::min(size_t(5), events.size()); i++) {
                    std::string title = events[i]["title"].get<std::string>();
                    std::string desc = events[i]["description"].get<std::string>();
                    embed.add_field(title, desc, false);
                }
            }

            event.reply(dpp::message(event.command.channel_id, embed).set_flags(dpp::m_ephemeral));
        }
    });
}

// ============ MAIN BOT ============
int main() {
    std::string token = BOT_TOKEN;

    // Try environment variable
    const char* env_token = std::getenv("DISCORD_BOT_TOKEN");
    if (env_token) {
        token = std::string(env_token);
    }

    if (token.empty()) {
        Logger::error("DISCORD_BOT_TOKEN not set! Set via environment or hardcode");
        return 1;
    }
    if (static_cast<uint64_t>(LIVE_MAP_CHANNEL_ID) == 0) {
        Logger::error("LIVE_MAP_CHANNEL_ID not set or not a number");
        return 1;
    }

    Logger::info("Starting Kenshi Live Map Bot v2.0");

    dpp::cluster bot(token);
    bot.on_log(dpp::utility::cout_logger());

    bot.on_ready([&bot](const dpp::ready_t& event) {
        Logger::info("Bot conectado y listo!");
        Logger::info("Canal Live Map: " + std::to_string(LIVE_MAP_CHANNEL_ID));

        // Start update loop
        if (!dpp::run_once<struct start_loop>()) return;
        bot.messages_get(LIVE_MAP_CHANNEL_ID, 0, 0, 0, 50, [&bot](const dpp::confirmation_callback_t& cb) {
            if (cb.is_error()) {
                Logger::error("No puedo leer el canal: " + cb.get_error().message);
            } else {
                for (const auto& [id, m] : cb.get<dpp::message_map>()) {
                    if (m.author.id == bot.me.id && !m.embeds.empty() &&
                        m.embeds[0].title.rfind("KENSHI LIVE MAP", 0) == 0) {
                        std::lock_guard<std::mutex> lock(globalMapState.stateMutex);
                        globalMapState.messageID = id;
                    }
                }
            }
            std::thread(liveMapUpdateLoop, std::ref(bot)).detach();
        });
    });

    setupButtonHandlers(bot);

    bot.start(dpp::st_wait);

    return 0;
}
