export const environment = {
  production: false,
  /** Public site URL used for canonical links and Open Graph tags. */
  siteUrl: 'https://www.propertypro.in',
  /**
   * PropertyPro ASP.NET Core Web API base URL (no trailing slash). No credentials ever live in the frontend —
   * the browser only holds the signed-in user's short-lived JWT.
   * Development: the API from `dotnet run` (launchSettings http profile). CORS allows http://localhost:4200.
   */
  apiUrl: 'http://localhost:5080/api',
  map: {
    /**
     * Free OpenStreetMap tiles via Leaflet (BSD-2-Clause). The OSM tile servers are a donated, rate-limited service:
     * fine for development/demos, but production traffic needs your own tile server or a provider that permits it.
     * See https://operations.osmfoundation.org/policies/tiles/
     */
    tileUrl: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
    attribution: '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a> contributors',
    defaultCenter: [23.0365, 72.51] as [number, number],
    defaultZoom: 12
  }
};
