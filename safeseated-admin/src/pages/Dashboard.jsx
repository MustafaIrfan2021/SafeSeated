import { useEffect, useState } from 'react';
import { api } from '../api';
import { Stat, Table } from '../ui';
import { money } from '../constants';

function unavailable(value, format = String) {
  return value == null ? 'Not tracked' : format(value);
}

export default function Dashboard({ go }) {
  const [dashboard, setDashboard] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const today = new Date().toLocaleDateString('en-GB', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
  });

  async function load() {
    setLoading(true);
    setError('');
    try {
      const result = await api.adminDashboard();
      if (!result || typeof result !== 'object') {
        throw new Error('The API returned an invalid dashboard response.');
      }
      setDashboard(result);
    } catch (requestError) {
      setError(requestError.message || 'Could not load dashboard data.');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    load();
  }, []);

  const pendingActions = dashboard ? [
    ['Driver verifications', dashboard.pendingDriverVerifications, 'drivers', 'driver applications'],
    ['Passenger verifications', dashboard.pendingPassengerVerifications, 'passengers', 'passenger checks'],
    ['Open complaints', dashboard.openComplaints, 'safety', 'complaints'],
  ] : [];
  const totalActions = pendingActions.reduce((total, [, count]) => total + count, 0);

  return (<>
    <div className="hero">
      <small>{today}</small>
      <h1>Welcome back, Admin</h1>
      <p>{loading ? 'Loading live platform data…'
        : error ? 'Dashboard data could not be loaded.'
          : totalActions ? `${totalActions} items need your attention.`
            : 'Everything is up to date.'}</p>
      <div className="chips">
        {!loading && !error && pendingActions.filter(([, count]) => count > 0).map(([, count, tab, label]) => (
          <button key={tab} className="chip" onClick={() => go(tab)}>
            <b>{count}</b> {label}
          </button>
        ))}
        <button className="chip" onClick={load} disabled={loading}>
          {loading ? 'Refreshing…' : 'Refresh'}
        </button>
      </div>
    </div>

    {error && <div className="note" role="alert">{error} <button className="alt" onClick={load}>Retry</button></div>}
    {loading && <div className="card emp" role="status">Loading dashboard data…</div>}
    {!loading && !error && dashboard && (<>
      <h2>Platform</h2>
      <div className="grid">
        <Stat icon="passengers" n={dashboard.totalPassengers} l="Passengers" />
        <Stat icon="drivers" n={dashboard.totalDrivers} l="Drivers" />
        <Stat icon="check" tone="warn"
          n={dashboard.pendingDriverVerifications + dashboard.pendingPassengerVerifications}
          l="Pending verifications" />
        <Stat icon="safety" tone="good" n={dashboard.approvedDrivers} l="Approved drivers" />
        <Stat icon="rides" n={dashboard.activeBookings} l="Active bookings" />
        <Stat icon="check" tone="good" n={dashboard.completedRides} l="Completed rides" />
        <Stat icon="alert" tone="bad"
          n={unavailable(dashboard.suspendedAccounts)} l="Suspended accounts" />
        <Stat icon="alert" tone={dashboard.openComplaints ? 'warn' : ''}
          n={dashboard.openComplaints} l="Open complaints" />
      </div>

      <h2>Finance</h2>
      {dashboard.finance ? (
        <div className="grid">
          <Stat icon="payments" n={money(dashboard.finance.generatedFees)} l="Fees generated" />
          <Stat icon="check" tone="good" n={money(dashboard.finance.collectedFees)} l="Fees collected" />
          <Stat icon="alert" tone="warn" n={money(dashboard.finance.outstandingFees)} l="Outstanding" />
          <Stat icon="log" n={dashboard.finance.pendingPaymentConfirmations} l="Awaiting confirmation" />
        </div>
      ) : (
        <div className="note">Payment and fee records are not stored by the backend, so finance totals are unavailable.</div>
      )}

      <div className="two">
        <div>
          <h2>Pending actions</h2>
          <Table head={['Task', 'Items', '']} rows={pendingActions.map(([task, count, tab]) => [
            task,
            <b>{count}</b>,
            <button onClick={() => go(tab)}>Open</button>,
          ])} />
        </div>
        <div>
          <h2>Recent activity</h2>
          {dashboard.recentActivity ? (
            <Table head={['When', 'Action', 'Target']} rows={dashboard.recentActivity.map(activity => [
              new Date(activity.when).toLocaleString(),
              activity.action,
              activity.target,
            ])} empty="No admin activity has been recorded." />
          ) : (
            <div className="note">Admin actions are not persisted by the backend, so activity history is unavailable.</div>
          )}
        </div>
      </div>
    </>)}
  </>);
}
