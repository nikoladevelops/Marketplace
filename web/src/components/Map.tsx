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
    url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
  />
);

export function MapView({ lat, lng }: { lat: number; lng: number }) {
  return (
    <MapContainer
      center={[lat, lng]}
      zoom={12}
      scrollWheelZoom={false}
      className="h-64 w-full rounded-2xl"
    >
      {tiles}
      <Marker position={[lat, lng]} icon={icon} />
    </MapContainer>
  );
}

// Click on the map to choose where the item is. Defaults to Sofia when nothing is chosen yet.
export function LocationPicker({
  value,
  onChange,
}: {
  value: { lat: number; lng: number } | null;
  onChange: (v: { lat: number; lng: number }) => void;
}) {
  function ClickHandler() {
    useMapEvents({
      click: (e) => onChange({ lat: round(e.latlng.lat), lng: round(e.latlng.lng) }),
    });
    return null;
  }
  return (
    <MapContainer
      center={value ? [value.lat, value.lng] : [42.6977, 23.3219]}
      zoom={value ? 12 : 7}
      className="h-72 w-full rounded-xl"
    >
      {tiles}
      <ClickHandler />
      {value && <Marker position={[value.lat, value.lng]} icon={icon} />}
    </MapContainer>
  );
}

const round = (n: number) => Math.round(n * 1e5) / 1e5;
