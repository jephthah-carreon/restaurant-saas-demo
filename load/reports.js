/* global __ENV */
// Many visitors reading the reports of the performance restaurant at once (D13.1 (7)). See README.md.
import { check, group, sleep } from 'k6';
import http from 'k6/http';

const domain = __ENV.APP_BASE_DOMAIN || 'demo.localhost';
// Never the live demo: the load would hit every visitor, and the server isn't one to measure on.
if (!/^[a-z0-9.-]+\.localhost$/.test(domain)) {
  throw new Error(
    `${domain} isn't on this computer. The load test runs only against a local stack.`,
  );
}

const host = `big-data-bistro.${domain}`;
const origin = `https://${host}`;
const dayMs = 86_400_000;
/** The last day with orders (VolumeOptions.LastDay). Counting back from it asks for the same days whenever this runs. */
const lastDay = Date.UTC(2026, 11, 24);

export const options = {
  hosts: { [host]: '127.0.0.1' },
  insecureSkipTLSVerify: true,
  summaryTrendStats: ['med', 'p(95)', 'max', 'count'],
  scenarios: {
    visitors: {
      executor: 'constant-vus',
      vus: Number(__ENV.VISITORS || 10),
      duration: __ENV.DURATION || '3m',
      gracefulStop: '60s',
    },
  },
  // For each read, the time of the answers alone: one that was given up on after 30 seconds says nothing about speed, so
  // those are counted apart.
  thresholds: Object.fromEntries(
    ['dashboard', 'days', 'products', 'taxes'].flatMap((name) => [
      [`http_req_duration{name:${name},expected_response:true}`, ['p(95)<60000']],
      [`http_req_failed{name:${name}}`, ['rate<0.01']],
    ]),
  ),
};

/** One sign-in for all visitors, who share the demo account anyway. */
export function setup() {
  http.get(`${origin}/api/auth/csrf-token`);
  const token = http.cookieJar().cookiesForURL(origin)['__Host-XSRF-TOKEN']?.[0];
  if (!token) {
    throw new Error('Big Data Bistro does not answer. Start the stack as README.md says.');
  }

  const signIn = http.post(`${origin}/api/auth/demo/analyst`, null, {
    headers: { Origin: origin, 'X-XSRF-TOKEN': decodeURIComponent(token) },
  });
  if (signIn.status !== 200) {
    throw new Error(
      `The analyst couldn't sign in (${signIn.status}). Is the performance restaurant there?`,
    );
  }

  return Object.entries(http.cookieJar().cookiesForURL(origin))
    .map(([name, [value]]) => `${name}=${value}`)
    .join('; ');
}

export default function visit(cookies) {
  // Everyone asks for other days, or the 30 seconds an answer is kept would hide the database.
  const days = 30 + Math.floor(Math.random() * 336);
  const to = new Date(lastDay - dayMs * Math.floor(Math.random() * 700));
  const from = new Date(to.getTime() - dayMs * (days - 1));
  const period = `period=custom&from=${isoDay(from)}&to=${isoDay(to)}`;

  group('reports', () => {
    read('dashboard', `dashboard?${period}&compare=false`, cookies);
    read('days', `sales-by-day?${period}`, cookies);
    read('products', `products?${period}`, cookies);
    read('taxes', `taxes?${period}`, cookies);
  });
}

function read(name, path, cookies) {
  const answer = http.get(`${origin}/api/backoffice/reports/${path}`, {
    headers: { Cookie: cookies },
    tags: { name },
    timeout: '60s',
  });
  check(answer, { answered: ({ status }) => status === 200 });
  // Time to look at it.
  sleep(1 + Math.random() * 2);
}

const isoDay = (date) => date.toISOString().slice(0, 10);
