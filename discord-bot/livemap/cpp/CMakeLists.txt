cmake_minimum_required(VERSION 3.15)
project(KenshiLiveMapBot)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} -O2 -Wall -Wextra")

# Find packages
find_package(dpp REQUIRED)
find_package(CURL REQUIRED)
find_package(PkgConfig REQUIRED)

# Include nlohmann/json (header-only)
include_directories(/usr/include /usr/local/include)

# Create executable
add_executable(kenshi_livemap_bot kenshi_live_map_bot_v2.cpp)

# Link libraries
target_link_libraries(kenshi_livemap_bot
    dpp
    CURL::libcurl
    pthread
)

# Install target
install(TARGETS kenshi_livemap_bot DESTINATION bin)

# Compiler optimizations
if(MSVC)
    target_compile_options(kenshi_livemap_bot PRIVATE /O2 /W4)
else()
    target_compile_options(kenshi_livemap_bot PRIVATE -O2 -Wall -Wextra -Wpedantic)
endif()

# Print configuration
message(STATUS "")
message(STATUS "===== Kenshi Live Map Bot v2.0 Configuration =====")
message(STATUS "C++ Standard: ${CMAKE_CXX_STANDARD}")
message(STATUS "Build Type: ${CMAKE_BUILD_TYPE}")
message(STATUS "Compiler: ${CMAKE_CXX_COMPILER}")
message(STATUS "dpp found: ${dpp_FOUND}")
message(STATUS "CURL found: ${CURL_FOUND}")
message(STATUS "===================================================")
message(STATUS "")
