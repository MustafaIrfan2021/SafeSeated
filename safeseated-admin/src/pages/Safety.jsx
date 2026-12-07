import { useEffect, useState } from 'react';
import { api } from '../api';
import { Head, Table, Tag } from '../ui';

function formatTime(value) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? 'Unknown' : date.toLocaleString();
}

function emergencyContact(alert) {
  const contact = alert.user?.emergencyContactPhone;
  return contact
    ? <a href={`tel:${contact}`}>{alert.user.emergencyContactName || 'Emergency contact'} · {contact}</a>
    : 'Not configured';
}

function alertLocation(alert) {
  if (!Number.isFinite(alert.latitude) || !Number.isFinite(alert.longitude)) {
    return 'Unavailable';
  }
  const url = `https://www.google.com/maps/search/?api=1&query=${alert.latitude},${alert.longitude}`;
  return <a href={url} target="_blank" rel="noreferrer">View map</a>;
}

export default function Safety() {
  const [alerts, setAlerts] = useState([]);
  const [complaints, setComplaints] = useState([]);
  const [error, setError] = useState('');
  const [complaintsError, setComplaintsError] = useState('');
  const [loading, setLoading] = useState(true);
  const [complaintsLoading, setComplaintsLoading] = useState(true);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError('');
    api.emergencyAlerts()
      .then(items => {
        if (!Array.isArray(items)) throw new Error('The API returned an invalid SOS alert list.');
        if (active) setAlerts(items);
      })
      .catch(cause => {
        if (active) setError(cause.message || 'Could not load SOS alerts.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => { active = false; };
  }, [reload]);

  useEffect(() => {
    let active = true;
    setComplaintsLoading(true);
    setComplaintsError('');
    api.adminComplaints()
      .then(items => {
        if (!Array.isArray(items)) throw new Error('The API returned an invalid complaint list.');
        if (active) setComplaints(items);
      })
      .catch(cause => {
        if (active) setComplaintsError(cause.message || 'Could not load complaints.');
      })
      .finally(() => {
        if (active) setComplaintsLoading(false);
      });
    return () => { active = false; };
  }, [reload]);

  const rows = alerts.map(alert => [
    formatTime(alert.createdAt),
    <>{alert.user?.name || 'Unknown user'}<small><br />{alert.role || alert.user?.role || 'Unknown role'} · {alert.user?.phone || 'No phone'}</small></>,
    emergencyContact(alert),
    alert.ride
      ? <>{alert.ride.pickup} → {alert.ride.destination}<small><br />{alert.ride.status} · {formatTime(alert.ride.departureTime)}</small></>
      : 'Not linked to a ride',
    alertLocation(alert),
    <Tag s={alert.status || 'Open'} />,
  ]);
  const complaintRows = complaints.map(complaint => [
    formatTime(complaint.createdAt),
    <>{complaint.reporter?.name || 'Unknown user'}<small><br />{complaint.reporter?.email || 'No email'}</small></>,
    complaint.description,
    complaint.ride
      ? `${complaint.ride.pickup} → ${complaint.ride.destination}`
      : 'Not linked to a ride',
    <Tag s={complaint.status} />,
  ]);

  return (<>
    <Head title="Safety and complaints" sub="Review unresolved complaints and recent SOS alerts from authenticated accounts." />
    <div className="note">SOS alerts are stored for Admin review. The system does not automatically contact emergency services or dispatch a response team.</div>
    <h2>Open complaints</h2>
    {complaintsLoading && <p className="emp">Loading complaints…</p>}
    {complaintsError && <div className="note" role="alert">{complaintsError}<button className="alt" onClick={() => setReload(value => value + 1)}>Retry</button></div>}
    {!complaintsLoading && !complaintsError && (
      <Table head={['Filed', 'Reporter', 'Complaint', 'Ride', 'Status']}
        rows={complaintRows} empty="No unresolved complaints." />
    )}
    <h2>Emergency SOS alerts</h2>
    {loading && <p className="emp">Loading SOS alerts…</p>}
    {error && <div className="note" role="alert">{error}<button className="alt" onClick={() => setReload(value => value + 1)}>Retry</button></div>}
    {!loading && !error && alerts.length === 0 && <p className="emp">No SOS alerts have been received.</p>}
    {!loading && !error && alerts.length > 0 && (
      <Table head={['Received', 'User', 'Emergency contact', 'Ride', 'Location', 'Status']} rows={rows} />
    )}
    <button className="alt" onClick={() => setReload(value => value + 1)} disabled={loading}>Refresh alerts</button>
  </>);
}
