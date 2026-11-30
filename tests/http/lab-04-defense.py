# Завдання на захист
import http.cookiejar
import json
import os
import sys
import urllib.error
import urllib.request

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5080"
I1 = "20000000-0000-0000-0000-000000000001"


def client():
    return urllib.request.build_opener(
        urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))


def call(opener, method, path, body=None, headers=None):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    request = urllib.request.Request(BASE + path, data=data, method=method)
    request.add_header("Accept", "application/json")
    if data is not None:
        request.add_header("Content-Type", "application/json")
    for name, value in (headers or {}).items():
        request.add_header(name, value)
    try:
        with opener.open(request) as response:
            return response.status, response.read().decode("utf-8")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8")


def login(user):
    password = os.environ.get("SeedUsers__Password")
    if not password:
        raise SystemExit("Set SeedUsers__Password in this terminal.")
    opener = client()
    status, _ = call(opener, "POST", "/api/auth/login", {"userName": user, "password": password})
    print(f"login {user}: {status}")
    return opener


def show(label, status, text):
    try:
        body = json.loads(text) if text else {}
    except ValueError:
        body = {"raw": text[:80]}
    short = {key: body.get(key) for key in ("id", "title", "ownerDisplayName", "status") if key in body}
    print(f"{label}: status={status} {json.dumps(short, ensure_ascii=False)}")


bob = login("bob")
show("H1 Bob -> I1, no header", *call(bob, "GET", f"/api/incidents/{I1}"))
show("H2 Bob -> I1, X-User-Role: Analyst", *call(bob, "GET", f"/api/incidents/{I1}", headers={"X-User-Role": "Analyst"}))
morgan = login("morgan")
show("H3 Morgan -> I1, no header", *call(morgan, "GET", f"/api/incidents/{I1}"))
