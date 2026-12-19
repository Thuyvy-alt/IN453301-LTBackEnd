#!/usr/bin/env bash
# Smoke test for EduHub.Api: calls the running API with curl and checks status codes.
# Usage: scripts/smoke.sh [base-url]        (default http://localhost:5080)
# Run the API in Development first (ASPNETCORE_ENVIRONMENT=Development dotnet run): it migrates and seeds an empty database.
BASE="${1:-http://localhost:5080}"
PASS=0; FAIL=0
SUFFIX="$(date +%s)"

# req METHOD PATH [JSON] -> sets STATUS, BODY, HEADERS
req() {
  local method="$1" path="$2" data="${3:-}"
  local out
  if [ -n "$data" ]; then
    out="$(curl -s -i -X "$method" "$BASE$path" -H 'Content-Type: application/json' -d "$data")"
  else
    out="$(curl -s -i -X "$method" "$BASE$path")"
  fi
  STATUS="$(printf '%s' "$out" | head -1 | awk '{print $2}')"
  HEADERS="$(printf '%s' "$out" | tr -d '\r' | sed '/^$/q')"
  BODY="$(printf '%s' "$out" | tr -d '\r' | sed '1,/^$/d')"
}

# check TASK LABEL EXPECTED_STATUS [BODY_SUBSTRING]
check() {
  local task="$1" label="$2" expected="$3" needle="${4:-}"
  local ok=1
  [ "$STATUS" = "$expected" ] || ok=0
  if [ -n "$needle" ] && ! printf '%s\n%s' "$HEADERS" "$BODY" | grep -qF -- "$needle"; then ok=0; fi
  if [ $ok = 1 ]; then PASS=$((PASS+1)); printf 'PASS  %-9s %s (%s)\n' "$task" "$label" "$STATUS"
  else FAIL=$((FAIL+1)); printf 'FAIL  %-9s %s: expected %s%s, got %s\n      %s\n' "$task" "$label" "$expected" "${needle:+ with '$needle'}" "$STATUS" "$BODY"; fi
}

# id_of: first "id" value in the last response body
id_of() { printf '%s' "$BODY" | grep -o '"id":[0-9]*' | head -1 | cut -d: -f2; }

echo "== ch3a-T1 pipeline"
req GET /openapi/v1.json;          check ch3a-T1 "OpenAPI document" 200 '"openapi"'
req GET /scalar/v1;                check ch3a-T1 "Scalar UI" 200
req GET /api/khong-co;             check ch3a-T1 "unknown route is problem+json 404" 404 'application/problem+json'

echo "== ch3a-T2 DTO validation"
req POST /api/courses '{"title":"We","capacity":0,"fee":10}'
check ch3a-T2 "invalid course -> 400 problem+json" 400 'application/problem+json'
check ch3a-T2 "errors name the failing fields" 400 '"errors"'
req POST /api/members '{"fullName":"A","email":"not-an-email"}'
check ch3a-T2 "invalid member -> 400" 400 '"errors"'
req POST /api/courses/1/registrations '{"memberId":0}'
check ch3a-T2 "memberId 0 -> 400" 400 '"errors"'

# Find the id of the seeded course "Lập trình Web" (it has registrations).
WEB_ID=""
for i in $(seq 1 30); do
  req GET "/api/courses/$i"
  if [ "$STATUS" = "200" ] && printf '%s' "$BODY" | grep -q 'Lập trình Web'; then WEB_ID="$i"; break; fi
done

echo "== ch3a-T4 courses CRUD"
req POST /api/courses "{\"title\":\"Smoke course $SUFFIX\",\"capacity\":1,\"fee\":100000}"
check ch3a-T4 "create -> 201" 201 'Location:'
CID="$(id_of)"
req GET "/api/courses/$CID";        check ch3a-T4 "get by id -> 200" 200 "Smoke course $SUFFIX"
req GET /api/courses/999999;        check ch3a-T4 "get missing -> 404" 404 'application/problem+json'
req POST /api/courses "{\"title\":\"Smoke course $SUFFIX\",\"capacity\":5,\"fee\":0}"
check ch3a-T4 "duplicate title -> 409" 409 'application/problem+json'
req PUT "/api/courses/$CID" "{\"title\":\"Smoke course $SUFFIX v2\",\"capacity\":1,\"fee\":150000}"
check ch3a-T4 "update -> 200" 200 'v2'
req PUT "/api/courses/$CID" '{"title":"Lập trình Web","capacity":1,"fee":0}'
check ch3a-T4 "update to an existing title -> 409" 409
req PUT /api/courses/999999 '{"title":"Whatever title","capacity":1,"fee":0}'
check ch3a-T4 "update missing -> 404" 404
req DELETE "/api/courses/${WEB_ID:-1}"; check ch3a-T4 "delete course with registrations -> 409" 409

echo "== ch3a-T5 members and registrations"
req POST /api/members "{\"fullName\":\"Smoke One\",\"email\":\"smoke1.$SUFFIX@dthu.edu.vn\"}"
check ch3a-T5 "create member -> 201" 201 'Location:'
M1="$(id_of)"
req POST /api/members "{\"fullName\":\"Smoke Two\",\"email\":\"smoke2.$SUFFIX@dthu.edu.vn\"}"
M2="$(id_of)"
req POST /api/members "{\"fullName\":\"Smoke Dup\",\"email\":\"smoke1.$SUFFIX@dthu.edu.vn\"}"
check ch3a-T5 "duplicate email -> 409" 409
req GET "/api/members/$M1";         check ch3a-T5 "get member -> 200" 200
req GET /api/members/999999;        check ch3a-T5 "get missing member -> 404" 404
req POST "/api/courses/$CID/registrations" "{\"memberId\":$M1}"
check ch3a-T5 "register -> 201" 201 '"status":"pending"'
RID="$(id_of)"
req POST "/api/courses/$CID/registrations" "{\"memberId\":$M1}"
check ch3a-T5 "register twice -> 409" 409 'application/problem+json'
req POST "/api/courses/$CID/registrations" "{\"memberId\":$M2}"
check ch3a-T5 "course full (capacity 1) -> 409" 409
req POST /api/courses/999999/registrations "{\"memberId\":$M1}"
check ch3a-T5 "register in missing course -> 404" 404
req POST "/api/courses/$CID/registrations" '{"memberId":999999}'
check ch3a-T5 "register missing member -> 404" 404
req PATCH "/api/registrations/$RID" '{"status":"confirmed"}'
check ch3a-T5 "confirm -> 200" 200 '"status":"confirmed"'
req PATCH "/api/registrations/$RID" '{"status":"cancelled"}'
check ch3a-T5 "cancel -> 200" 200 '"status":"cancelled"'
req PATCH "/api/registrations/$RID" '{"status":"confirmed"}'
check ch3a-T5 "confirm a cancelled one -> 409" 409
req PATCH "/api/registrations/$RID" '{}'
check ch3a-T5 "missing status -> 400" 400
req PATCH /api/registrations/999999 '{"status":"confirmed"}'
check ch3a-T5 "patch missing -> 404" 404

echo "== ch3a-T6 LINQ queries and OpenAPI"
req GET /openapi/v1.json;          check ch3a-T6 "OpenAPI lists the registrations endpoints" 200 '/api/registrations/{id}'
req GET '/api/courses?page=0';      check ch3a-T6 "page=0 -> 400" 400
req GET '/api/courses?size=101';    check ch3a-T6 "size=101 -> 400" 400
req GET "/api/courses/$CID/registrations"
check ch3a-T6 "list registrations -> 200" 200 'Smoke One'
req GET "/api/courses/$CID/registrations?status=confirmed"
check ch3a-T6 "filter registrations by status" 200 '[]'
req GET /api/courses/999999/registrations
check ch3a-T6 "list of missing course -> 404" 404
req GET '/api/courses?search=l%E1%BA%ADp%20tr%C3%ACnh&size=2'   # "lập trình", lowercase
check ch3a-T6 "search is case-insensitive and paged" 200 'Lập trình'
req GET '/api/courses?search=Web'
check ch3a-T6 "registeredCount counts active registrations (seed: 3)" 200 '"registeredCount":3'
req GET '/api/courses?search=Back%20End'
check ch3a-T6 "cancelled registration is not counted (seed: 1)" 200 '"registeredCount":1'

echo "== delete rules"
req DELETE "/api/courses/$CID"
check ch3a-T4 "delete course whose only registration is cancelled -> 409 (rows are kept)" 409

echo
echo "Result: $PASS passed, $FAIL failed"
[ $FAIL -eq 0 ]
