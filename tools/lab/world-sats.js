/* Satellite internet on the "My internet" map (Adeeb, 1 Dec): not part of your path unless you're on one - shown so the
   world map has the whole picture. Checked 1 Dec 2026 against the operators' own pages and public PoP lists.
   GEO: geostationary satellites sit over the equator at a fixed longitude - [name, longitude, operator].
   POPS: main cities where Starlink hands traffic to the internet - [city, lat, lon]. It adds new ones every month,
   so this is the main set, not all; your own trace shows yours. Amazon Leo publishes none yet. */
const SAT_GEO = [["Jupiter 1", -107.1, "HughesNet"], ["Jupiter 2", -97.1, "HughesNet"], ["Jupiter 3", -95, "HughesNet"], ["ViaSat-3 F1", -89, "Viasat"]];
const SAT_POPS = [["Seattle", 47.61, -122.33], ["San Jose", 37.34, -121.89], ["Los Angeles", 34.05, -118.24], ["Salt Lake City", 40.76, -111.89], ["Phoenix", 33.45, -112.07],
  ["Denver", 39.74, -104.99], ["Dallas", 32.78, -96.8], ["Chicago", 41.88, -87.63], ["Atlanta", 33.75, -84.39], ["Ashburn", 39.04, -77.49], ["Frankfurt", 50.11, 8.68],
  ["Lagos", 6.52, 3.38], ["Nairobi", -1.29, 36.82], ["Johannesburg", -26.2, 28.05], ["Singapore", 1.35, 103.82], ["Tokyo", 35.68, 139.69], ["Sydney", -33.87, 151.21]];
