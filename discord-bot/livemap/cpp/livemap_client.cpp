#include <dpp/dpp.h>
#include <iostream>
#include <curl/curl.h>
#include <nlohmann/json.hpp>
#include <thread>
#include <chrono>

using json = nlohmann::json;

// Configuration
const std::string API_BASE = "https://livemap.example.com";
const std::string API_KEY = "your-api-key-here";
const std::string BOT_TOKEN = "your-bot-token-here";

// Callback for CURL responses
static size_t WriteCallback(void* contents, size_t size, size_t nmemb, std::string* s) {
    s->append((char*)contents, size * nmemb);
    return size * nmemb;
}

/**
 * Fetch frontline data from API
 * GET /api/livemap/frontline
 */
json getFrontlineData() {
    CURL* curl = curl_easy_init();
    std::string readBuffer;

    std::string url = API_BASE + "/api/livemap/frontline";
    std::string header = "X-API-Key: " + API_KEY;

    if(curl) {
        curl_easy_setopt(curl, CURLOPT_URL, url.c_str());
        curl_easy_setopt(curl, CURLOPT_HTTPHEADER, curl_slist_append(NULL, header.c_str()));
        curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
        curl_easy_setopt(curl, CURLOPT_WRITEDATA, &readBuffer);
        curl_easy_perform(curl);
        curl_easy_cleanup(curl);
    }

    try {
        return json::parse(readBuffer);
    } catch(...) {
        return json::object();
    }
}

/**
 * Fetch diplomatic/political data from API
 * GET /api/livemap/factions
 */
json getDiplomaticData() {
    CURL* curl = curl_easy_init();
    std::string readBuffer;

    std::string url = API_BASE + "/api/livemap/factions";
    std::string header = "X-API-Key: " + API_KEY;

    if(curl) {
        curl_easy_setopt(curl, CURLOPT_URL, url.c_str());
        curl_easy_setopt(curl, CURLOPT_HTTPHEADER, curl_slist_append(NULL, header.c_str()));
        curl_easy_setopt(curl, CURLOPT_WRITEFUNCTION, WriteCallback);
        curl_easy_setopt(curl, CURLOPT_WRITEDATA, &readBuffer);
        curl_easy_perform(curl);
        curl_easy_cleanup(curl);
    }

    try {
        return json::parse(readBuffer);
    } catch(...) {
        return json::object();
    }
}

/**
 * Update Rich Presence: Live Frontline Map
 */
void updateFrontlinePresence(dpp::cluster& bot) {
    json frontline = getFrontlineData();

    if(frontline.empty()) return;

    try {
        std::string territory = frontline["name"].get<std::string>();
        int active_wars = frontline["summary"]["active_wars"].get<int>();
        int active_alliances = frontline["summary"]["active_alliances"].get<int>();

        dpp::activity activity;
        activity.name = "Live Frontline Map";
        activity.type = dpp::at_game;
        activity.state = "Battle at: " + territory;
        activity.details = std::to_string(active_wars) + " Active Wars | " +
                          std::to_string(active_alliances) + " Alliances";
        activity.start = std::time(nullptr);

        // Assets for Rich Presence
        activity.assets.large_image = "frontline_map";
        activity.assets.large_text = "Kenshi - Live Frontline";
        activity.assets.small_image = "battle_active";
        activity.assets.small_text = "In Combat";

        // Buttons
        dpp::activity::party_size ps;
        ps.current_size = active_wars;
        ps.max_size = 10;
        activity.party_size = ps;

        bot.set_presence(activity);
        std::cout << "[FRONTLINE] Rich Presence Updated: " << territory << std::endl;

    } catch(const std::exception& e) {
        std::cerr << "[FRONTLINE] Error updating presence: " << e.what() << std::endl;
    }
}

/**
 * Update Rich Presence: Diplomatic Status & Political Power Map
 */
void updateDiplomaticPresence(dpp::cluster& bot) {
    json diplomatic = getDiplomaticData();

    if(diplomatic.empty()) return;

    try {
        // Get dominant faction
        std::string dominantFaction = "Capital Rebelde";
        int factionCount = 0;
        int totalWars = 0;
        int totalTreaties = 0;

        if(diplomatic.contains("summary")) {
            factionCount = diplomatic["summary"]["total_factions"].get<int>();
            totalWars = diplomatic["summary"]["active_wars"].get<int>();
            totalTreaties = diplomatic["summary"]["active_alliances"].get<int>();
        }

        // Get faction with most control
        if(diplomatic.contains("factions") && diplomatic["factions"].is_array()) {
            int maxControl = 0;
            for(auto& faction : diplomatic["factions"]) {
                int control = faction["territory_control"].get<int>();
                if(control > maxControl) {
                    maxControl = control;
                    dominantFaction = faction["name"].get<std::string>();
                }
            }
        }

        dpp::activity activity;
        activity.name = "Diplomatic Status & Political Power";
        activity.type = dpp::at_game;
        activity.state = "Dominant: " + dominantFaction;
        activity.details = std::to_string(factionCount) + " Factions | " +
                          std::to_string(totalWars) + " Wars | " +
                          std::to_string(totalTreaties) + " Treaties";
        activity.start = std::time(nullptr);

        // Assets for Rich Presence
        activity.assets.large_image = "political_map";
        activity.assets.large_text = "Kenshi - Diplomatic Map";
        activity.assets.small_image = "alliance_active";
        activity.assets.small_text = "Diplomacy Active";

        // Party info
        dpp::activity::party_size ps;
        ps.current_size = factionCount;
        ps.max_size = 10;
        activity.party_size = ps;

        bot.set_presence(activity);
        std::cout << "[DIPLOMATIC] Rich Presence Updated: " << dominantFaction << std::endl;

    } catch(const std::exception& e) {
        std::cerr << "[DIPLOMATIC] Error updating presence: " << e.what() << std::endl;
    }
}

/**
 * Background thread to update presence every 30 seconds
 */
void presenceUpdateLoop(dpp::cluster& bot) {
    bool showFrontline = true;

    while(true) {
        std::this_thread::sleep_for(std::chrono::seconds(30));

        // Alternate between frontline and diplomatic every 30 seconds
        if(showFrontline) {
            updateFrontlinePresence(bot);
        } else {
            updateDiplomaticPresence(bot);
        }

        showFrontline = !showFrontline;
    }
}

/**
 * Main bot initialization
 */
int main() {
    dpp::cluster bot(BOT_TOKEN);

    bot.on_log(dpp::utility::cout_logger());

    bot.on_ready([&bot](const dpp::ready_t& event) {
        std::cout << "Art of War - Live Map Bot is ready!" << std::endl;

        // Start presence update loop in background thread
        std::thread presenceThread(presenceUpdateLoop, std::ref(bot));
        presenceThread.detach();
    });

    // Slash command: /frontline
    bot.on_slashcommand([&bot](const dpp::slashcommand_t& event) {
        if(event.command.get_command_name() == "frontline") {
            json frontline = getFrontlineData();

            dpp::embed embed;
            embed.set_title("Live Frontline Map");
            embed.set_color(0xFF6600);
            embed.set_description("Real-time battle status and territorial control");

            if(!frontline.empty()) {
                embed.add_field("Active Wars", std::to_string(frontline["summary"]["active_wars"].get<int>()));
                embed.add_field("Alliances", std::to_string(frontline["summary"]["active_alliances"].get<int>()));
            }

            event.reply(dpp::message().add_embed(embed));
        }
    });

    // Slash command: /diplomacy
    bot.on_slashcommand([&bot](const dpp::slashcommand_t& event) {
        if(event.command.get_command_name() == "diplomacy") {
            json diplomatic = getDiplomaticData();

            dpp::embed embed;
            embed.set_title("Diplomatic Status & Political Power Map");
            embed.set_color(0x9900FF);
            embed.set_description("Faction alliances and political influence");

            if(!diplomatic.empty() && diplomatic.contains("summary")) {
                embed.add_field("Total Factions", std::to_string(diplomatic["summary"]["total_factions"].get<int>()));
                embed.add_field("Active Wars", std::to_string(diplomatic["summary"]["active_wars"].get<int>()));
                embed.add_field("Treaties", std::to_string(diplomatic["summary"]["active_alliances"].get<int>()));
            }

            event.reply(dpp::message().add_embed(embed));
        }
    });

    bot.start(dpp::st_wait);

    return 0;
}
