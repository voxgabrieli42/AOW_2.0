export const urlMappings = {
  'art-of-war': {
    name: 'Art of War Kenshi',
    description: 'Sistema de gestión de facciones para Art of War: Kenshi',
    baseUrl: process.env.LIVEMAP_PUBLIC_URL || 'http://127.0.0.1:4010',
    version: '1.0.0',
    documentation: {
      wiki: 'https://docs.example.com/art-of-war',
      apiDocs: 'https://docs.example.com/api',
      github: 'https://github.com/user/art-of-war-bot'
    },
    endpoints: {
      factionCreation: {
        prefix: 'faction_creation',
        path: '/api/factions/create',
        method: 'POST',
        description: 'Crear nueva facción',
        requires: ['name', 'description', 'color'],
        documentation: {
          example: JSON.stringify({
            name: 'Capital Rebelde',
            description: 'Facción principal de resistencia',
            color: '#FF5733'
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/create-faction',
          demo: 'https://youtube.example.com/watch?v=faction-creation',
          screenshot: 'https://cdn.example.com/screenshots/faction-create.png'
        }
      },
      factionManagement: {
        prefix: 'faction_creation',
        path: '/api/factions/:id/manage',
        method: 'PUT',
        description: 'Gestionar facción existente',
        documentation: {
          example: JSON.stringify({
            id: 'faction_123',
            name: 'Capital Rebelde Mejorada',
            description: 'Facción principal actualizada',
            color: '#00AA00'
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/manage-faction',
          demo: 'https://youtube.example.com/watch?v=faction-management',
          screenshot: 'https://cdn.example.com/screenshots/faction-manage.png'
        }
      },
      factionList: {
        prefix: 'faction_creation',
        path: '/api/factions',
        method: 'GET',
        description: 'Listar todas las facciones',
        documentation: {
          response: JSON.stringify([
            {
              id: 'faction_1',
              name: 'Capital Rebelde',
              members: 450,
              level: 5,
              color: '#FF5733'
            }
          ], null, 2),
          tutorial: 'https://docs.example.com/tutorials/list-factions',
          demo: 'https://youtube.example.com/watch?v=faction-list',
          screenshot: 'https://cdn.example.com/screenshots/faction-list.png'
        }
      },
      cityCreation: {
        prefix: 'faction_creation',
        path: '/api/cities/create',
        method: 'POST',
        description: 'Crear ciudad para facción',
        requires: ['factionId', 'name', 'location'],
        documentation: {
          example: JSON.stringify({
            factionId: 'faction_123',
            name: 'Capital Principal',
            location: 'Región Central',
            level: 1
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/create-city',
          demo: 'https://youtube.example.com/watch?v=city-creation',
          screenshot: 'https://cdn.example.com/screenshots/city-create.png'
        }
      },
      cityMusic: {
        prefix: 'faction_creation',
        path: '/api/cities/:id/music',
        method: 'PUT',
        description: 'Configurar música de ciudad',
        documentation: {
          example: JSON.stringify({
            cityId: 'city_456',
            genre: 'medieval',
            playlist: 'https://playlist.example.com/medieval.m3u',
            volume: 80
          }, null, 2),
          tutorial: 'https://docs.example.com/tutorials/city-music',
          demo: 'https://youtube.example.com/watch?v=city-music',
          screenshot: 'https://cdn.example.com/screenshots/city-music.png'
        }
      }
    }
  }
};

export function getRouteByPrefix(prefix) {
  for (const [key, mapping] of Object.entries(urlMappings)) {
    for (const [endpoint, config] of Object.entries(mapping.endpoints)) {
      if (config.prefix === prefix) {
        return {
          ...config,
          mappingName: key,
          mappingDescription: mapping.description,
          baseUrl: mapping.baseUrl
        };
      }
    }
  }
  return null;
}

export function getAllRoutesByPrefix(prefix) {
  const routes = [];
  for (const [key, mapping] of Object.entries(urlMappings)) {
    for (const [endpoint, config] of Object.entries(mapping.endpoints)) {
      if (config.prefix === prefix) {
        routes.push({
          name: endpoint,
          ...config,
          mappingName: key,
          baseUrl: mapping.baseUrl
        });
      }
    }
  }
  return routes;
}
