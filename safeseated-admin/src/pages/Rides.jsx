import { useEffect, useState } from 'react';
import { api } from '../api';
import { money } from '../constants';
import { Head, Table, Tag } from '../ui';

const PAGE_SIZE = 20;
const RIDE_STATUSES = ['Active', 'Cancelled', 'Completed', 'Removed'];
const BOOKING_STATUSES = ['Pending', 'Accepted', 'Rejected', 'Active', 'Completed', 'Cancelled'];

function formatDate(value) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '-' : date.toLocaleString();
}

function shortId(value) {
  return value?.slice(0, 8) || '-';
}

export default function Rides() {
  const [tab, setTab] = useState('rides');
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('All');
  const [page, setPage] = useState(1);
  const [reload, setReload] = useState(0);
  const [result, setResult] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError('');
    setResult(null);

    const load = tab === 'rides' ? api.adminRides : api.adminBookings;
    load({ page, pageSize: PAGE_SIZE, search, status })
      .then(response => {
        const validPagination = Number.isInteger(response?.page)
          && response.page >= 1
          && Number.isInteger(response?.pageSize)
          && response.pageSize >= 1
          && Number.isInteger(response?.totalCount)
          && response.totalCount >= 0
          && Number.isInteger(response?.totalPages)
          && response.totalPages >= 0;
        if (!Array.isArray(response?.data) || !validPagination) {
          throw new Error('The API returned an invalid records page.');
        }
        if (active) setResult(response);
      })
      .catch(cause => {
        if (active) setError(cause.message || 'Could not load records.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => { active = false; };
  }, [tab, page, search, status, reload]);

  const statuses = tab === 'rides' ? RIDE_STATUSES : BOOKING_STATUSES;
  const pageInfo = result;

  function changeTab(nextTab) {
    setTab(nextTab);
    setStatus('All');
    setPage(1);
  }

  const rows = tab === 'rides'
    ? (result?.data || []).map(ride => [
      <span title={ride.id}>{shortId(ride.id)}</span>,
      ride.driverName || 'Unknown driver',
      `${ride.pickup} → ${ride.destination}`,
      formatDate(ride.departureTime),
      ride.totalSeats,
      money(ride.farePerSeat),
      <Tag s={ride.status} />,
    ])
    : (result?.data || []).map(booking => [
      <span title={booking.id}>{shortId(booking.id)}</span>,
      booking.passengerName || 'Unknown passenger',
      <span title={booking.rideId}>{shortId(booking.rideId)}</span>,
      `${booking.pickup} → ${booking.destination}`,
      booking.seatsRequested,
      money(booking.fareTotal),
      formatDate(booking.departureTime),
      <Tag s={booking.status} />,
    ]);

  return (<>
    <Head
      title="Rides & bookings"
      sub="Review persisted rides and passenger booking requests"
    >
      <button className="alt" onClick={() => setReload(value => value + 1)} disabled={loading}>
        {loading ? 'Loading…' : 'Refresh'}
      </button>
    </Head>
    <div className="toolbar">
      <div className="seg">
        <button className={tab === 'rides' ? 'on' : ''} onClick={() => changeTab('rides')}>Rides</button>
        <button className={tab === 'bookings' ? 'on' : ''} onClick={() => changeTab('bookings')}>Bookings</button>
      </div>
      <input
        placeholder="Search full ID, name or route"
        value={search}
        onChange={event => {
          setSearch(event.target.value);
          setPage(1);
        }}
      />
      <select
        aria-label={`Filter ${tab} by status`}
        value={status}
        onChange={event => {
          setStatus(event.target.value);
          setPage(1);
        }}
      >
        <option value="All">All statuses</option>
        {statuses.map(value => <option key={value} value={value}>{value}</option>)}
      </select>
    </div>

    {error && (
      <div className="note" role="alert">
        {error} <button className="alt" onClick={() => setReload(value => value + 1)}>Retry</button>
      </div>
    )}
    {loading && <div className="card emp" role="status">Loading {tab}…</div>}
    {!loading && !error && result && (
      <>
        <Table
          head={tab === 'rides'
            ? ['Ride', 'Driver', 'Route', 'Departure', 'Seats', 'Fare / seat', 'Status']
            : ['Booking', 'Passenger', 'Ride', 'Route', 'Seats', 'Fare', 'Departure', 'Status']}
          rows={rows}
          empty={`No ${tab} match the current search and filter.`}
        />
        <div className="toolbar" aria-label="Pagination">
          <span>
            {pageInfo.totalCount === 0
              ? 'No records'
              : `Page ${pageInfo.page} of ${pageInfo.totalPages} · ${pageInfo.totalCount} records`}
          </span>
          <button
            className="alt"
            disabled={pageInfo.page <= 1 || loading}
            onClick={() => setPage(current => Math.max(1, current - 1))}
          >
            Previous
          </button>
          <button
            className="alt"
            disabled={pageInfo.page >= pageInfo.totalPages || loading}
            onClick={() => setPage(current => current + 1)}
          >
            Next
          </button>
        </div>
      </>
    )}
  </>);
}
