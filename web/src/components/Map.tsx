import L from 'leaflet';
import markerIcon from 'leaflet/dist/images/marker-icon.png';
import markerIcon2x from 'leaflet/dist/images/marker-icon-2x.png';
import markerShadow from 'leaflet/dist/images/marker-shadow.png';
import { MapContainer, Marker, TileLayer, useMapEvents } from 'react-leaflet';

// Leaflet looks for its marker images relative to its CSS; with a bundler we pass them explicitly.
const icon = L.icon({
  iconUrl: markerIcon,
  iconRetinaUrl: markerIcon2x,
  shadowUrl: markerShadow,
  iconSize: [25, 41],
  iconAnchor: [12, 41],
});

const tiles = (
  <TileLayer
    attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
    url="https://tile.openstreetmap.org/{z}/{x}/{y}.png"
  />
);

// On touch screens a one-finger swipe over the map must scroll the page, not move the map: otherwise a
// map that fills the screen width traps the visitor. Two fingers still zoom it.
const touch = L.Browser.mobile;

export function MapView({ lat, lng }: { lat: number; lng: number }) {
  return (
    <MapContainer
      center={[lat, lng]}
      zoom={12}
      scrollWheelZoom={false}
      dragging={!touch}
      className="h-64 w-full rounded-2xl"
    >
      {tiles}
      <Marker position={[lat, lng]} icon={icon} />
    </MapContainer>
  );
}

type Point = { lat: number; lng: number };

// Click on the map to choose where the item is. Defaults to Sofia when nothing is chosen yet.
export function LocationPicker({
  value,
  onChange,
}: {
  value: Point | null;
  onChange: (v: Point) => void;
}) {
  return (
    <MapContainer
      center={value ? [value.lat, value.lng] : [42.6977, 23.3219]}
      zoom={value ? 12 : 7}
      className="h-72 w-full rounded-xl"
    >
      {tiles}
      <ClickToChoose onChange={onChange} />
      {value && <Marker position={[value.lat, value.lng]} icon={icon} />}
    </MapContainer>
  );
}

function ClickToChoose({ onChange }: { onChange: (v: Point) => void }) {
  useMapEvents({
    click: (e) => {
      // The world repeats sideways on the map; wrap() turns a click on a copy into -180..180.
      const { lat, lng } = e.latlng.wrap();
      onChange({ lat: round(lat), lng: round(lng) });
    },
  });
  return null;
}

const round = (n: number) => Math.round(n * 1e5) / 1e5;
