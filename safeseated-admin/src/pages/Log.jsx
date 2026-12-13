import { useEffect, useState } from 'react';
import { api } from '../api';
import { Head, Table, Tag } from '../ui';

const PAGE_SIZE = 20;
const EVENT_TYPES = [
  ['BookingCreated', 'Booking created'],
  ['BookingAccepted', 'Booking accepted'],
  ['BookingRejected', 'Booking rejected'],
  ['BookingCancelled', 'Booking cancelled'],
  ['RideCancelled', 'Ride cancelled'],
  ['EmergencySosCreated', 'Emergency SOS created'],
];

function formatDate(value) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '-' : date.toLocaleString();
}

function shortId(value) {
  return value?.slice(0, 8) || '-';
}

function dateTimeBound(value, endOfDay = false) {
  if (!value) return '';
  const date = new Date(`${value}T${endOfDay ? '23:59:59.999' : '00:00:00'}`);
  return Number.isNaN(date.getTime()) ? '' : date.toISOString();
}

function csvCell(value) {
  return `"${String(value ?? '').replace(/"/g, '""')}"`;
}

export default function Log() {
  const [search, setSearch] = useState('');
  const [eventType, setEventType] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [page, setPage] = useState(1);
  const [reload, setReload] = useState(0);
  const [result, setResult] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;
    setResult(null);

    if (from && to && from > to) {
      setError('The start date must be on or before the end date.');
      setLoading(false);
      return () => { active = false; };
    }

    setLoading(true);
    setError('');
    api.adminActivityEvents({
      page,
      pageSize: PAGE_SIZE,
      search,
      eventType,
      from: dateTimeBound(from),
      to: dateTimeBound(to, true),
    })
      .then(response => {
        const validPagination = Number.isInteger(response?.page)
          && response.page >= 1
          && Number.isInteger(response?.pageSize)
          && response.pageSize >= 1
          && Number.isInteger(response?.totalCount)
          && response.totalCount >= 0
          && Number.isInteger(response?.totalPages)
          && response.totalPages >= 0;
        if (!Array.isArray(response?.items) || !validPagination) {
          throw new Error('The API returned an invalid activity page.');
        }
        if (active) setResult(response);
      })
      .catch(cause => {
        if (active) setError(cause.message || 'Could not load activity events.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => { active = false; };
  }, [page, search, eventType, from, to, reload]);

  function exportCsv() {
    const items = result?.items || [];
    const csv = [
      ['When', 'Event type', 'Actor', 'Role', 'Details', 'Related user ID', 'Booking ID', 'Ride ID']
        .map(csvCell).join(','),
      ...items.map(item => [
        item.occurredAt,
        item.eventType,
        item.actorName,
        item.actorRole,
        item.description,
        item.relatedUserId,
        item.relatedBookingId,
        item.relatedRideId,
      ].map(csvCell).join(',')),
    ].join('\n');
    const a = document.createElement('a');
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv' }));
    a.href = url;
    a.download = `safeseated-activity-page-${result?.page || page}.csv`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 0);
  }

  const rows = (result?.items || []).map(item => {
    const related = [
      item.relatedUserId && `User ${shortId(item.relatedUserId)}`,
      item.relatedBookingId && `Booking ${shortId(item.relatedBookingId)}`,
      item.relatedRideId && `Ride ${shortId(item.relatedRideId)}`,
    ].filter(Boolean);

    return [
      formatDate(item.occurredAt),
      <Tag s={item.eventType || 'Unknown event'} />,
      <>{item.actorName || 'Unknown user'}<small><br />{item.actorRole || 'Unknown role'} · {shortId(item.actorUserId)}</small></>,
      item.description || '-',
      related.length ? related.join(' · ') : '-',
    ];
  });

  return (<>
    <Head title="Activity log" sub="Backend-recorded booking, ride, and safety events">
      <button
        className="alt"
        onClick={() => setReload(value => value + 1)}
        disabled={loading}
      >
        {loading ? 'Loading…' : 'Refresh'}
      </button>
      <button onClick={exportCsv} disabled={loading || !result?.items?.length}>
        Export page CSV
      </button>
    </Head>

    <div className="toolbar">
      <input
        aria-label="Search activity"
        placeholder="Search event, actor, or details"
        maxLength={100}
        value={search}
        onChange={event => {
          setSearch(event.target.value);
          setPage(1);
        }}
      />
      <select
        aria-label="Filter activity by event type"
        value={eventType}
        onChange={event => {
          setEventType(event.target.value);
          setPage(1);
        }}
      >
        <option value="">All event types</option>
        {EVENT_TYPES.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
      </select>
      <input
        type="date"
        aria-label="Activity from date"
        value={from}
        onChange={event => {
          setFrom(event.target.value);
          setPage(1);
        }}
      />
      <input
        type="date"
        aria-label="Activity to date"
        value={to}
        onChange={event => {
          setTo(event.target.value);
          setPage(1);
        }}
      />
    </div>

    {error && (
      <div className="note" role="alert">
        {error} <button className="alt" onClick={() => setReload(value => value + 1)}>Retry</button>
      </div>
    )}
    {loading && <div className="card emp" role="status">Loading activity events…</div>}
    {!loading && !error && result && (
      <>
        <Table
          head={['When', 'Event', 'Actor', 'Details', 'Related records']}
          rows={rows}
          empty="No activity events match the current search and filters."
        />
        <div className="toolbar" aria-label="Activity pagination">
          <span>
            {result.totalCount === 0
              ? 'No events'
              : `Page ${result.page} of ${result.totalPages} · ${result.totalCount} events`}
          </span>
          <button
            className="alt"
            disabled={result.page <= 1 || loading}
            onClick={() => setPage(current => Math.max(1, current - 1))}
          >
            Previous
          </button>
          <button
            className="alt"
            disabled={result.page >= result.totalPages || loading}
            onClick={() => setPage(current => current + 1)}
          >
            Next
          </button>
        </div>
      </>
    )}
  </>);
}
