#include <dpp/dpp.h>
#include <iostream>
#include <curl/curl.h>
#include <nlohmann/json.hpp>
#include <thread>
#include <chrono>
#include <queue>
#include <mutex>

using json = nlohmann::json;

// Configuration
const std::string API_BASE = "https://livemap.example.com";
const std::string API_KEY = "your-api-key-here";
const std::string BOT_TOKEN = "your-bot-token-here";
const dpp::snowflake LIVE_MAP_CHANNEL_ID = <channel-id>; // Replace with your channel ID

// Global state
struct MapState {
    dpp::snowflake messageID;
    json lastFactionData;
    json lastEvents;
    int activeWars = 0;
    int activeBattles = 0;
    std::mutex stateMutex;
};

MapState mapState;

// CURL callback
static size_t WriteCallback(void* contents, size_t size, size_t nmemb, std::string* s) {
    s->append((char*)contents, size * nmemb);
    return size * nmemb;
}

/**
 * Fetch faction data from Kenshi server via Tailscale
 */
json fetchKenshiData() {
    CURL* curl = curl_easy_init();
    std::string readBuffer;

    std::string url = API_BASE + "/api/livemap/factions";
    std::string header = "X-API-Key: " + API_KEY;

    if(curl) {
        struct curl_slist* headers = NULL;
        headers = curl_slist_append(headers, header.c_str());
        headers = curl_slist_append(headers, "Content-Type: application/json");

        curl_easy_setopt(curl, CURLOPT_URL, url.c_str());
        curl_easy_setopt(curl, CURLOPT_HTTPHEADER, headers);
        curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
        curl_easy_setopt(curl, CURLOPT_WRITEDATA, &readBuffer);
        curl_easy_setopt(curl, CURLOPT_TIMEOUT, 5L);

        CURLcode res = curl_easy_perform(curl);

        curl_slist_free_all(headers);
        curl_easy_cleanup(curl);

        if(res != CURLE_OK) {
            std::cerr << "CURL Error: " << curl_easy_strerror(res) << std::endl;
            return json::object();
        }
    }

    try {
        return json::parse(readBuffer);
    } catch(...) {
        return json::object();
    }
}

/**
 * Fetch recent battle events
 */
json fetchBattleEvents() {
    CURL* curl = curl_easy_init();
    std::string readBuffer;

    std::string url = API_BASE + "/api/livemap/events?limit=10";
    std::string header = "X-API-Key: " + API_KEY;

    if(curl) {
        struct curl_slist* headers = NULL;
        headers = curl_slist_append(headers, header.c_str());

        curl_easy_setopt(curl, CURLOPT_URL, url.c_str());
        curl_easy_setopt(curl, CURLOPT_HTTPHEADER, headers);
        curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
        curl_easy_setopt(curl, CURLOPT_WRITEDATA, &readBuffer);
        curl_easy_setopt(curl, CURLOPT_TIMEOUT, 5L);

        curl_easy_perform(curl);

        curl_slist_free_all(headers);
        curl_easy_cleanup(curl);
    }

    try {
        auto response = json::parse(readBuffer);
        if(response.contains("data")) return response["data"];
        return response;
    } catch(...) {
        return json::array();
    }
}

/**
 * Generate Discord embed for live map
 */
dpp::embed generateLiveMapEmbed(const json& factionData, const json& events) {
    dpp::embed embed;
    embed.set_title("KENSHI LIVE MAP - Real-time Battles");
    embed.set_color(0xFF0000);
    embed.set_thumbnail("https://cdn.discordapp.com/emojis/⚔️.png");

    // Faction status fields
    if(factionData.contains("factions")) {
        std::string factionStatus;
        int idx = 0;

        for(auto& faction : factionData["factions"]) {
            if(idx++ < 3) { // Show top 3 factions
                std::string name = faction["name"].get<std::string>();
                int control = faction["territory_control"].get<int>();
                int military = faction["military_strength"].get<int>();

                factionStatus += "• **" + name + "**\n";
                factionStatus += "  Territory: " + std::to_string(control) + "% | Military: " + std::to_string(military) + "\n";
            }
        }

        embed.add_field("Active Factions", factionStatus);
    }

    // Battle events
    if(events.is_array() && events.size() > 0) {
        std::string battleInfo = "🔴 **LIVE BATTLES:**\n";

        for(size_t i = 0; i < std::min(size_t(3), events.size()); i++) {
            auto& event = events[i];

            if(event.contains("title")) {
                battleInfo += "⚔️ " + event["title"].get<std::string>() + "\n";
            }
        }

        embed.add_field("Active Conflicts", battleInfo);
    } else {
        embed.add_field("Active Conflicts", "✅ No active battles - Realm is peaceful");
    }

    // Statistics
    if(factionData.contains("summary")) {
        auto summary = factionData["summary"];
        std::string stats = "";
        stats += "Total Factions: " + std::to_string(summary["total_factions"].get<int>()) + "\n";
        stats += "Wars: " + std::to_string(summary["active_wars"].get<int>()) + "\n";
        stats += "Treaties: " + std::to_string(summary["active_alliances"].get<int>()) + "\n";

        embed.add_field("Statistics", stats);
    }

    embed.set_footer(dpp::embed_footer()
        .set_text("Live data from Kenshi Server • Last updated: " +
                  std::string(std::ctime(new time_t(std::time(NULL))))));

    return embed;
}

/**
 * Update live map message in Discord
 */
void updateLiveMap(dpp::cluster& bot) {
    try {
        // Fetch data from Kenshi server
        json factionData = fetchKenshiData();
        json events = fetchBattleEvents();

        // Generate embed
        dpp::embed embed = generateLiveMapEmbed(factionData, events);

        // Create message with interactive components
        dpp::message msg(LIVE_MAP_CHANNEL_ID, embed);

        // Add buttons for interaction
        dpp::component actionRow;
        actionRow.type = dpp::cot_action_row;
        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("refresh_map")
            .set_label("Refresh Map")
            .set_style(dpp::cos_primary));

        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("show_details")
            .set_label("Faction Details")
            .set_style(dpp::cos_secondary));

        actionRow.components.push_back(dpp::component()
            .set_type(dpp::cot_button)
            .set_id("battle_history")
            .set_label("Battle History")
            .set_style(dpp::cos_secondary));

        msg.add_component(actionRow);

        // Update or create message
        {
            std::lock_guard<std::mutex> lock(mapState.stateMutex);

            if(mapState.messageID.empty()) {
                // First time - create message
                bot.message_create(msg, [](const dpp::confirmation_callback_t& callback) {
                    if(callback.is_error()) {
                        std::cerr << "Error creating message: " << callback.get_error().message << std::endl;
                    } else {
                        mapState.messageID = callback.get<dpp::message>().id;
                        std::cout << "[LIVE MAP] Message created: " << mapState.messageID << std::endl;
                    }
                });
            } else {
                // Update existing message
                msg.id = mapState.messageID;
                bot.message_edit(msg, [](const dpp::confirmation_callback_t& callback) {
                    if(callback.is_error()) {
                        std::cerr << "Error updating message: " << callback.get_error().message << std::endl;
                    } else {
                        std::cout << "[LIVE MAP] Message updated" << std::endl;
                    }
                });
            }

            mapState.lastFactionData = factionData;
            mapState.lastEvents = events;
        }

    } catch(const std::exception& e) {
        std::cerr << "[LIVE MAP] Error: " << e.what() << std::endl;
    }
}

/**
 * Background thread to update map every 5 seconds
 */
void liveMapUpdateLoop(dpp::cluster& bot) {
    std::cout << "[LIVE MAP] Update thread started - refreshing every 5 seconds" << std::endl;

    while(true) {
        std::this_thread::sleep_for(std::chrono::seconds(5));
        updateLiveMap(bot);
    }
}

/**
 * Main bot initialization
 */
int main() {
    dpp::cluster bot(BOT_TOKEN);

    bot.on_log(dpp::utility::cout_logger());

    bot.on_ready([&bot](const dpp::ready_t& event) {
        std::cout << "Kenshi Live Map Bot is online!" << std::endl;
        std::cout << "Listening to channel: " << LIVE_MAP_CHANNEL_ID << std::endl;

        // Start live map update loop in background thread
        std::thread mapThread(liveMapUpdateLoop, std::ref(bot));
        mapThread.detach();
    });

    // Handle button interactions
    bot.on_button_click([&bot](const dpp::button_click_t& event) {
        if(event.custom_id == "refresh_map") {
            event.thinking(true);
            updateLiveMap(bot);
            event.reply("Map refreshed!");
        }
        else if(event.custom_id == "show_details") {
            event.thinking(true);

            json factionData = fetchKenshiData();
            dpp::embed detailEmbed;
            detailEmbed.set_title("Faction Details");
            detailEmbed.set_color(0x0099FF);

            if(factionData.contains("factions")) {
                for(auto& faction : factionData["factions"]) {
                    std::string details = "";
                    details += "Leader: " + faction["leader"].get<std::string>() + "\n";
                    details += "Territory: " + std::to_string(faction["territory_control"].get<int>()) + "%\n";
                    details += "Military: " + std::to_string(faction["military_strength"].get<int>()) + "\n";
                    details += "Morale: " + std::to_string(faction["morale"].get<int>()) + "%\n";
                    details += "Treasury: " + std::to_string(faction["treasury"].get<int>()) + "g";

                    detailEmbed.add_field(faction["name"].get<std::string>(), details);
                }
            }

            event.reply(dpp::message(event.command.channel_id, detailEmbed));
        }
        else if(event.custom_id == "battle_history") {
            event.thinking(true);

            json events = fetchBattleEvents();
            dpp::embed historyEmbed;
            historyEmbed.set_title("Recent Battles");
            historyEmbed.set_color(0xFF6600);

            if(events.is_array()) {
                for(size_t i = 0; i < std::min(size_t(5), events.size()); i++) {
                    auto& event = events[i];
                    historyEmbed.add_field(
                        event["title"].get<std::string>(),
                        event["description"].get<std::string>()
                    );
                }
            }

            event.reply(dpp::message(event.command.channel_id, historyEmbed));
        }
    });

    bot.start(dpp::st_wait);

    return 0;
}
