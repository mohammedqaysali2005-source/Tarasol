import http from 'k6/http';
import { check, group, sleep } from 'k6';

export const options = {
  stages: [
    { duration: '30s', target: 50 },
    { duration: '1m', target: 200 },
    { duration: '1m', target: 200 },
    { duration: '20s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate==0'],
    'http_req_duration{endpoint:write}': ['p(95)<500'],
    'http_req_duration{endpoint:search}': ['p(95)<2000'],
    'http_req_duration{endpoint:read}': ['p(95)<500'],
  },
};

const BASE_URL = __ENV.TARASOL_BASE_URL || 'http://localhost:5000';
const USERNAME = __ENV.TARASOL_TEST_USER || 'chairman';
const PASSWORD = __ENV.TARASOL_TEST_PASSWORD || 'Tarasol@Demo2026!';

export function setup() {
  const res = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({
      username: USERNAME,
      password: PASSWORD,
      clientApp: 'WpfDesktop',
      deviceName: 'k6-load-runner',
    }),
    { headers: { 'Content-Type': 'application/json' } }
  );

  check(res, { 'login succeeded': (r) => r.status === 200 });
  const body = res.json();
  return {
    token: body.accessToken,
    deptId: body.user.departmentId,
  };
}

export default function (data) {
  const headers = {
    Authorization: `Bearer ${data.token}`,
    'Content-Type': 'application/json',
  };

  group('dashboard_and_queues', () => {
    const dashRes = http.get(`${BASE_URL}/api/dashboard/summary`, {
      headers,
      tags: { endpoint: 'read' },
    });
    check(dashRes, { 'dashboard 200': (r) => r.status === 200 });

    const qRes = http.get(`${BASE_URL}/api/routings/queues`, {
      headers,
      tags: { endpoint: 'read' },
    });
    check(qRes, { 'queues 200': (r) => r.status === 200 });
  });

  group('search_normalized', () => {
    const sRes = http.get(
      `${BASE_URL}/api/correspondences?search=${encodeURIComponent('الاراضى الاداريه')}&page=1&pageSize=25`,
      { headers, tags: { endpoint: 'search' } }
    );
    check(sRes, { 'search 200': (r) => r.status === 200 });
  });

  group('create_correspondence', () => {
    const createRes = http.post(
      `${BASE_URL}/api/correspondences`,
      JSON.stringify({
        direction: 1,
        classificationAr: 'معاملة إدارية',
        sourceTypeAr: 'جهة خارجية',
        subject: `اختبار حمل متزامن ${__VU}-${__ITER}`,
        summaryAr: 'تحقق من الترقيم الذري تحت 200 مستخدم متزامن',
        priority: 1,
        secrecyLevel: 1,
        ownerDepartmentId: data.deptId,
        needsReply: true,
      }),
      { headers, tags: { endpoint: 'write' } }
    );
    check(createRes, { 'created 201': (r) => r.status === 201 });
  });

  sleep(0.5);
}
