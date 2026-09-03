import http from 'k6/http';
import { check, group } from 'k6';

// SPEC 8's budget, as a gate rather than a report: k6 exits non-zero when either threshold is
// broken, so a pipeline stops instead of collecting a number nobody reads.
export const options = {
  vus: 10,
  duration: '30s',
  thresholds: {
    http_req_duration: ['p(95)<300'],
    http_req_failed: ['rate<0.01'],
  },
};

const BASE = __ENV.FOLIO_BASE || 'http://localhost:5000';
const SLUG = __ENV.FOLIO_SLUG || 'system-probe';

// Only public reads. A load test that wrote would need cleaning up afterwards and would measure
// the cleanup as much as the site.
export default function () {
  group('public reads', () => {
    const paths = [
      `/api/public/portfolios/${SLUG}`,
      `/api/public/portfolios/${SLUG}/sitemap.xml`,
      `/api/public/portfolios/${SLUG}/structured-data.json`,
      `/api/public/portfolios/${SLUG}/llms.txt`,
      `/api/public/portfolios/${SLUG}/cv?lens=Recruiter`,
      '/robots.txt',
    ];

    for (const path of paths) {
      const response = http.get(`${BASE}${path}`);

      check(response, {
        'answered 2xx': (r) => r.status >= 200 && r.status < 300,
        // The header exists so a slow response can say which layer was slow. Asserted here
        // because a load test that cannot attribute a regression is a load test that only
        // tells you something got worse.
        'reported its own timing': (r) => !!r.headers['Server-Timing'],
      });
    }
  });
}
