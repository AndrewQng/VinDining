import http from "k6/http";
import { check, group, sleep } from "k6";

const BASE_URL = (__ENV.BASE_URL || "http://localhost:5159").replace(/\/+$/, "");
const STAFF_USERNAME = __ENV.STAFF_USERNAME || "long.dh";
const STAFF_PASSWORD = __ENV.STAFF_PASSWORD || "VinDining@2026";
const TARGET_VUS = Number(__ENV.K6_VUS) || 30;

export const options = {
  stages: [
    { duration: "10s", target: Math.min(10, TARGET_VUS) },
    { duration: "20s", target: TARGET_VUS },
    { duration: "10s", target: 0 },
  ],
  thresholds: {
    http_req_duration: ["p(95)<500"],
    http_req_failed: ["rate<0.01"],
    checks: ["rate>0.99"],
  },
};

function parseJsonSafe(res) {
  try {
    return res.json();
  } catch {
    return null;
  }
}

function isJsonResponse(res) {
  const ct = res.headers["Content-Type"] || res.headers["content-type"] || "";
  return ct.toLowerCase().includes("application/json");
}

export function setup() {
  const reservationTime = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString();

  const loginRes = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({
      username: STAFF_USERNAME,
      password: STAFF_PASSWORD,
    }),
    {
      headers: { "Content-Type": "application/json" },
      tags: { name: "setup_login" },
    }
  );

  let token = null;
  if (loginRes.status === 200) {
    const body = parseJsonSafe(loginRes);
    if (body && typeof body.token === "string" && body.token.length > 0) {
      token = body.token;
    }
  }

  return { token, reservationTime };
}

export default function (data) {
  group("Public Read Endpoints", () => {
    const healthRes = http.get(`${BASE_URL}/api/health`, {
      tags: { endpoint: "health" },
    });
    const healthBody = parseJsonSafe(healthRes);
    check(healthRes, {
      "health status is 200": (r) => r.status === 200,
      "health content-type is json": (r) => isJsonResponse(r),
      "health status is Online": () => healthBody !== null && healthBody.status === "Online",
      "health duration < 500ms": (r) => r.timings.duration < 500,
    });

    const menuRes = http.get(`${BASE_URL}/api/menu/categories`, {
      tags: { endpoint: "menu_categories" },
    });
    const menuBody = parseJsonSafe(menuRes);
    check(menuRes, {
      "menu categories status is 200": (r) => r.status === 200,
      "menu categories content-type is json": (r) => isJsonResponse(r),
      "menu categories is non-empty array": () => Array.isArray(menuBody) && menuBody.length > 0,
      "menu categories duration < 500ms": (r) => r.timings.duration < 500,
    });

    const tastingRes = http.get(`${BASE_URL}/api/menu/tasting-menus`, {
      tags: { endpoint: "tasting_menus" },
    });
    const tastingBody = parseJsonSafe(tastingRes);
    check(tastingRes, {
      "tasting menus status is 200": (r) => r.status === 200,
      "tasting menus content-type is json": (r) => isJsonResponse(r),
      "tasting menus is array": () => Array.isArray(tastingBody),
      "tasting menus duration < 500ms": (r) => r.timings.duration < 500,
    });

    const availUrl = `${BASE_URL}/api/reservations/available-tables?reservationTime=${encodeURIComponent(
      data.reservationTime
    )}&partySize=2`;
    const availRes = http.get(availUrl, {
      tags: { endpoint: "available_tables" },
    });
    const availBody = parseJsonSafe(availRes);
    check(availRes, {
      "available tables status is 200": (r) => r.status === 200,
      "available tables content-type is json": (r) => isJsonResponse(r),
      "available tables is array": () => Array.isArray(availBody),
      "available tables duration < 500ms": (r) => r.timings.duration < 500,
    });
  });

  if (data && data.token) {
    group("Authenticated Read Endpoints", () => {
      const authParams = {
        headers: { Authorization: `Bearer ${data.token}` },
      };

      const tablesRes = http.get(`${BASE_URL}/api/tables`, {
        ...authParams,
        tags: { endpoint: "tables" },
      });
      const tablesBody = parseJsonSafe(tablesRes);
      check(tablesRes, {
        "tables status is 200": (r) => r.status === 200,
        "tables content-type is json": (r) => isJsonResponse(r),
        "tables is non-empty array": () => Array.isArray(tablesBody) && tablesBody.length > 0,
        "tables duration < 500ms": (r) => r.timings.duration < 500,
      });

      const kitchenRes = http.get(`${BASE_URL}/api/orders/kitchen/pending`, {
        ...authParams,
        tags: { endpoint: "kitchen_pending" },
      });
      const kitchenBody = parseJsonSafe(kitchenRes);
      check(kitchenRes, {
        "kitchen pending status is 200": (r) => r.status === 200,
        "kitchen pending content-type is json": (r) => isJsonResponse(r),
        "kitchen pending is array": () => Array.isArray(kitchenBody),
        "kitchen pending duration < 500ms": (r) => r.timings.duration < 500,
      });

      const invoicesRes = http.get(`${BASE_URL}/api/invoices`, {
        ...authParams,
        tags: { endpoint: "invoices" },
      });
      const invoicesBody = parseJsonSafe(invoicesRes);
      check(invoicesRes, {
        "invoices status is 200": (r) => r.status === 200,
        "invoices content-type is json": (r) => isJsonResponse(r),
        "invoices is array": () => Array.isArray(invoicesBody),
        "invoices duration < 500ms": (r) => r.timings.duration < 500,
      });
    });
  }

  sleep(1);
}
