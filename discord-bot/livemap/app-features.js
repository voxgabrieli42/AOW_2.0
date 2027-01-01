export const appMappings = {
  'art-of-war-exe': {
    name: 'Art of War.exe',
    type: 'Desktop Application',
    description: 'Game Server Preparation & Management Interface',
    version: '1.0.0',
    platform: 'Windows/Linux/Mac',
    baseUrl: process.env.LIVEMAP_PUBLIC_URL || 'http://127.0.0.1:4010',
    documentation: {
      wiki: 'https://docs.example.com/art-of-war-exe',
      userGuide: 'https://docs.example.com/guide/art-of-war-exe',
      github: 'https://github.com/user/art-of-war-exe'
    },
    features: {
      serverStatus: {
        name: 'Server Status',
        icon: '🖥️',
        description: 'Monitor active players and server health',
        endpoint: '/api/server/status',
        displays: [
          'Active Players Count',
          'Server Uptime',
          'Server Region',
          'Connection Latency',
          'Available Slots'
        ],
        documentation: {
          example: JSON.stringify({
            activePlayers: 42,
            maxPlayers: 100,
            uptime: '24h 15m',
            region: 'US-East',
            latency: '45ms',
            status: 'online'
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/server-status',
          demo: 'https://youtube.example.com/watch?v=server-status',
          screenshot: 'https://cdn.example.com/screenshots/server-status.png'
        }
      },

      factionStatus: {
        name: 'Faction Status Bars',
        icon: '📊',
        description: 'Visual faction dominance and strength indicators',
        endpoint: '/api/factions/status',
        displays: [
          'Faction Name',
          'Dominance Percentage',
          'Territory Control',
          'Military Strength',
          'Economic Power',
          'Faction Color/Icon'
        ],
        documentation: {
          example: JSON.stringify({
            factions: [
              {
                name: 'Capital Rebelde',
                dominance: 35,
                territory: 12,
                military: 450,
                economy: 8500,
                color: '#FF5733',
                icon: 'rebel.png'
              },
              {
                name: 'Fortaleza del Norte',
                dominance: 28,
                territory: 8,
                military: 320,
                economy: 6200,
                color: '#00AAFF',
                icon: 'fortress.png'
              }
            ]
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/faction-status',
          demo: 'https://youtube.example.com/watch?v=faction-bars',
          screenshot: 'https://cdn.example.com/screenshots/faction-status.png'
        }
      },

      characterProfile: {
        name: 'Character Profile',
        icon: '👤',
        description: 'Display player character information and status',
        endpoint: '/api/characters/profile',
        displays: [
          'Character Name',
          'Portrait/Avatar',
          'Level/Rank',
          'Faction Affiliation',
          'Political Status',
          'Skills',
          'Equipment',
          'Location'
        ],
        documentation: {
          example: JSON.stringify({
            characterId: 'char_12345',
            name: 'Kai Ashborn',
            portrait: 'https://cdn.example.com/portraits/kai-ashborn.png',
            level: 45,
            faction: 'Capital Rebelde',
            politicalStatus: 'Military Commander',
            skills: ['Sword Mastery', 'Leadership', 'Tactics'],
            equipment: ['Katana', 'Iron Armor'],
            location: 'Capital City'
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/character-profile',
          demo: 'https://youtube.example.com/watch?v=character-profile',
          screenshot: 'https://cdn.example.com/screenshots/character-profile.png'
        }
      },

      modDownload: {
        name: 'Automatic Mod Download',
        icon: '⬇️',
        description: 'One-click mod installation for Kenshi owners',
        endpoint: '/api/mods/download',
        features: [
          'Detect Kenshi Installation',
          'Auto-Download Latest Mod',
          'Automatic Installation',
          'Dependency Resolution',
          'Update Notifications'
        ],
        documentation: {
          example: JSON.stringify({
            modId: 'art-of-war-mod-v1',
            name: 'Art of War: Kenshi',
            version: '1.0.0',
            size: '2.5GB',
            kenshiPath: 'C:/Program Files/Kenshi',
            status: 'downloading',
            progress: 65
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/mod-download',
          demo: 'https://youtube.example.com/watch?v=mod-download',
          screenshot: 'https://cdn.example.com/screenshots/mod-download.png'
        }
      },

      factionJoin: {
        name: 'Faction Join System',
        icon: '👥',
        description: 'New players join pre-existing player factions',
        endpoint: '/api/factions/join',
        features: [
          'Browse Available Factions',
          'View Faction Requirements',
          'Join Faction',
          'Faction Notifications',
          'Role Assignment'
        ],
        documentation: {
          example: JSON.stringify({
            playerId: 'player_789',
            availableFactions: [
              {
                id: 'faction_1',
                name: 'Capital Rebelde',
                members: 450,
                level: 5,
                requirements: 'Level 1+',
                joinStatus: 'open'
              }
            ],
            selectedFaction: 'faction_1',
            role: 'Soldier'
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/faction-join',
          demo: 'https://youtube.example.com/watch?v=faction-join',
          screenshot: 'https://cdn.example.com/screenshots/faction-join.png'
        }
      },

      announcementBot: {
        name: 'Event Announcement Bot',
        icon: '📢',
        description: 'Automated announcements for major game events',
        endpoint: '/api/announcements/events',
        eventTypes: [
          'Major Battles',
          'Territory Conquest',
          'Faction Alliances',
          'Important Discoveries',
          'Server Events',
          'Maintenance Alerts'
        ],
        documentation: {
          example: JSON.stringify({
            eventId: 'event_5678',
            title: 'Capital Rebelde Conquers Northern Territory!',
            description: 'The mighty Capital Rebelde has successfully conquered the Northern Wastelands.',
            timestamp: '2026-12-08T14:30:00Z',
            faction: 'Capital Rebelde',
            impact: 'Territory +3, Dominance +8%',
            discordChannelId: process.env.ANNOUNCE_CHANNEL_ID || ''
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/announcements',
          demo: 'https://youtube.example.com/watch?v=announcements',
          screenshot: 'https://cdn.example.com/screenshots/announcements.png'
        }
      },

      kenshiCalendar: {
        name: 'Kenshi Calendar & Dynasty',
        icon: '📅',
        description: 'Calendar with Kenshi time and ruling dynasty',
        endpoint: '/api/calendar/status',
        displays: [
          'Kenshi Date',
          'Current Dynasty Name',
          'Dynasty Reign Duration',
          'Next Dynasty Change',
          'Historical Events',
          'Major Milestones'
        ],
        documentation: {
          example: JSON.stringify({
            kenshiDate: 'Year 1247, Season 3, Day 42',
            currentDynasty: 'The Iron Dynasty',
            dynastyStart: 'Year 1200',
            dynastyDuration: '47 years',
            leadingFaction: 'Capital Rebelde',
            nextChange: 'Year 1250',
            historicalEvents: [
              'The Great Conquest (Year 1200)',
              'The Rebellion Begins (Year 1225)',
              'The Alliance Forms (Year 1240)'
            ]
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/calendar',
          demo: 'https://youtube.example.com/watch?v=calendar',
          screenshot: 'https://cdn.example.com/screenshots/calendar.png'
        }
      }
    }
  }
};

export function getAppFeature(featureName) {
  return appMappings['art-of-war-exe'].features[featureName] || null;
}

export function getAllAppFeatures() {
  return Object.entries(appMappings['art-of-war-exe'].features).map(([key, value]) => ({
    key,
    ...value
  }));
}
