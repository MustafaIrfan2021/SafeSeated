import { useEffect, useState } from 'react';
import { CircleMarker, MapContainer, TileLayer, useMap } from 'react-leaflet';
import 'leaflet/dist/leaflet.css';
import './PublicTripTracking.css';

const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ||
  'http://localhost:5157/api'
).replace(/\/+$/, '');
const POLL_INTERVAL_MS = 5000;

function MapCenter({ location }) {
  const map = useMap();
  useEffect(() => {
    map.setView([location.latitude, location.longitude], map.getZoom());
  }, [location.latitude, location.longitude, map]);
  return null;
}

export default function PublicTripTracking({ token }) {
  const [location, setLocation] = useState(null);
  const [status, setStatus] = useState(token ? 'loading' : 'invalid');
  const [refreshError, setRefreshError] = useState('');

  useEffect(() => {
    if (!token) {
      setStatus('invalid');
      return undefined;
    }

    let disposed = false;
    let terminal = false;
    let timeoutId;
    let controller;

    async function refresh() {
      controller = new AbortController();
      try {
        const response = await fetch(
          `${API_BASE_URL}/public/trip-sharing/location`,
          {
            method: 'GET',
            headers: { 'X-Trip-Share-Token': token },
            cache: 'no-store',
            credentials: 'omit',
            referrerPolicy: 'no-referrer',
            signal: controller.signal,
          },
        );

        if (response.status === 404) {
          terminal = true;
          if (!disposed) {
            setLocation(null);
            setStatus('ended');
            setRefreshError('');
          }
          return;
        }
        if (response.status === 429) {
          throw new Error('Too many requests. Please wait before retrying.');
        }
        if (!response.ok) {
          throw new Error('The live location is temporarily unavailable.');
        }

        const payload = await response.json();
        const latitude = payload?.latitude;
        const longitude = payload?.longitude;
        const updatedAt = payload?.updatedAt;
        if (
          !Number.isFinite(latitude) ||
          latitude < -90 ||
          latitude > 90 ||
          !Number.isFinite(longitude) ||
          longitude < -180 ||
          longitude > 180 ||
          typeof updatedAt !== 'string' ||
          !Number.isFinite(Date.parse(updatedAt))
        ) {
          throw new Error('The live location response was invalid.');
        }
        if (!disposed) {
          setLocation({ latitude, longitude, updatedAt });
          setStatus('live');
          setRefreshError('');
        }
      } catch {
        if (!disposed && !controller.signal.aborted) {
          setStatus(current => current === 'loading' ? 'error' : current);
          setRefreshError('Live location is temporarily unavailable. Retrying shortly.');
        }
      } finally {
        if (!disposed && !terminal) {
          timeoutId = window.setTimeout(refresh, POLL_INTERVAL_MS);
        }
      }
    }

    refresh();
    return () => {
      disposed = true;
      window.clearTimeout(timeoutId);
      controller?.abort();
    };
  }, [token]);

  return (
    <main className="public-tracking">
      <header className="public-tracking__header">
        <div className="public-tracking__mark" aria-hidden="true">S</div>
        <div>
          <p className="public-tracking__eyebrow">SafeSeated</p>
          <h1>Live trip location</h1>
        </div>
      </header>

      <section className="public-tracking__content" aria-live="polite">
        {status === 'loading' && (
          <div className="public-tracking__notice">Loading the latest location…</div>
        )}
        {status === 'invalid' && (
          <div className="public-tracking__notice public-tracking__notice--error">
            This tracking link is invalid.
          </div>
        )}
        {status === 'ended' && (
          <div className="public-tracking__notice">
            This tracking link has expired or sharing has stopped.
          </div>
        )}
        {status === 'error' && (
          <div className="public-tracking__notice public-tracking__notice--error">
            {refreshError}
          </div>
        )}
        {location && (
          <>
            <div className="public-tracking__summary">
              <div>
                <h2>Latest location</h2>
                <p>
                  Updated {new Date(location.updatedAt).toLocaleString()}
                </p>
              </div>
              <span className="public-tracking__live">
                <span aria-hidden="true" /> Live
              </span>
            </div>
            {refreshError && (
              <p className="public-tracking__refresh-error">{refreshError}</p>
            )}
            <MapContainer
              center={[location.latitude, location.longitude]}
              zoom={15}
              scrollWheelZoom={false}
              className="public-tracking__map"
            >
              <TileLayer
                attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>'
                url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
              />
              <MapCenter location={location} />
              <CircleMarker
                center={[location.latitude, location.longitude]}
                radius={10}
                pathOptions={{
                  color: '#ffffff',
                  fillColor: '#5947c3',
                  fillOpacity: 1,
                  weight: 4,
                }}
              />
            </MapContainer>
          </>
        )}
      </section>

      <footer className="public-tracking__footer">
        Only the latest shared location is shown. No passenger identity or trip
        details are displayed.
      </footer>
    </main>
  );
}
