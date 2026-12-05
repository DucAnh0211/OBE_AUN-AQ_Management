"""SV4 evidence store (UC20–UC23) and the shared AUN-QA catalogue, against a DISPOSABLE stack only.

Needs: SMOKE_BASE (API), SMOKE_ADMIN_EMAIL / SMOKE_ADMIN_PASSWORD (bootstrap admin of that stack) and
SMOKE_DATABASE_URL (libpq URL of the same database; used once to plant a temporary SAR excerpt because
claims are produced by the SAR pipeline, not by this API). Creates uniquely named fixtures.
"""
import base64
import io
import os
import uuid
import zipfile

import httpx
import psycopg

BASE = os.environ["SMOKE_BASE"]
_host = BASE.split("//")[-1].split("/")[0]
assert _host not in {f"{h}:{p}" for h in ("localhost", "127.0.0.1") for p in (5099, 8080)}, "Never run against the shared stack (API 5099 / web 8080)"
ADMIN_EMAIL = os.environ["SMOKE_ADMIN_EMAIL"]
ADMIN_PASSWORD = os.environ["SMOKE_ADMIN_PASSWORD"]
DATABASE = os.environ["SMOKE_DATABASE_URL"]
tag = uuid.uuid4().hex[:8].upper()
checks = 0


def check(r, status=200):
    global checks
    statuses = status if isinstance(status, tuple) else (status,)
    assert r.status_code in statuses, (r.request.method, str(r.request.url), r.status_code, r.text[:1500])
    checks += 1
    return r.json() if r.content and "json" in r.headers.get("content-type", "") else None


user_ids = {}


class PatientTransport(httpx.HTTPTransport):
    """Uploads and AI work share the API's "report-work" rate limit; wait out a 429 instead of failing the run."""

    def handle_request(self, request):
        import time
        for _ in range(20):
            response = super().handle_request(request)
            if response.status_code != 429:
                return response
            response.close()
            time.sleep(4)
        return response


def login(email, password, new_password="EvidenceSmoke456!"):
    c = httpx.Client(base_url=BASE, timeout=60, transport=PatientTransport())
    session = check(c.post("/api/auth/login", json={"email": email, "password": password}))
    c.headers["Authorization"] = "Bearer " + session["accessToken"]
    if session["user"]["mustChangePassword"]:
        session = check(c.post("/api/auth/change-password", json={"currentPassword": password, "newPassword": new_password}))
        c.headers["Authorization"] = "Bearer " + session["accessToken"]
    user_ids[id(c)] = session["user"]["id"]
    return c


try:
    admin = login(ADMIN_EMAIL, ADMIN_PASSWORD)
except AssertionError:
    admin = login(ADMIN_EMAIL, "EvidenceSmoke456!")


def member(actor, role, suffix, school=None):
    email = f"{tag}-{suffix}@example.test".lower()
    check(actor.post("/api/admin/users", json={"email": email, "fullName": suffix, "role": role,
                                               "temporaryPassword": "EvidenceSmoke123!", "universityId": school}), 201)
    return login(email, "EvidenceSmoke123!")


schools = [check(admin.post("/api/curriculum/universities", json={"code": f"EV{tag}{i}", "name": f"Evidence school {tag} {i}"}), 201) for i in (1, 2)]
sa = member(admin, "school_admin", "admin-a", schools[0]["id"])
sb = member(admin, "school_admin", "admin-b", schools[1]["id"])
lecturer = member(sa, "lecturer", "lecturer-a")
student = member(sa, "student", "student-a")

# --- Phase 0: one AUN-QA catalogue for every school, edited by the global admin only.
for actor in (sa, sb, lecturer, student):
    frameworks = check(actor.get("/api/accreditation/frameworks"))
    assert [f["code"] + " " + f["version"] for f in frameworks] == ["AUN-QA-PROGRAMME 4.0"], frameworks
framework = frameworks[0]
assert check(sa.get("/api/accreditation/frameworks?status=draft"))[0]["status"] == "published"  # filter is admin-only
draft = {"code": f"SMOKE-{tag}", "version": "1", "sourceTitle": "smoke"}
check(sa.post("/api/accreditation/frameworks", json=draft), 403)
created = check(admin.post("/api/accreditation/frameworks", json=draft), 201)
assert created["id"] not in [f["id"] for f in check(sa.get("/api/accreditation/frameworks"))]  # drafts stay private
check(sa.get(f"/api/accreditation/frameworks/{created['id']}"), 403)
check(admin.delete(f"/api/accreditation/frameworks/{created['id']}"), 204)
tree = check(student.get(f"/api/accreditation/frameworks/{framework['id']}/tree"))
requirements = {r["code"]: r["id"] for c in tree["criteria"] for r in c["requirements"]}
assert len(requirements) == 53
expectations = check(student.get(f"/api/accreditation/frameworks/{framework['id']}/evidence-expectations"))
assert len(expectations) == 72 and sum(e["kind"] == "lms_data" for e in expectations) == 8
assert expectations[0]["criterionCode"] == "1" and expectations[0]["sourcePage"] == 18


# --- Per-school programme, version, course and accreditation round.
def programme(actor, school):
    p = check(actor.post("/api/curriculum/programs", json={"universityId": school, "code": "IT", "name": "Software engineering"}), 201)
    v = check(actor.post(f"/api/curriculum/programs/{p['id']}/versions", json={"versionCode": "2026", "sourceVersionId": None}), 201)
    c = check(actor.post(f"/api/curriculum/program-versions/{v['id']}/courses",
                         json={"institutionalCode": "900111", "name": "Testing course", "credits": 3, "semester": "1", "displayOrder": 1}), 201)
    r = check(actor.post(f"/api/accreditation/programs/{p['id']}/accreditations",
                         json={"frameworkId": framework["id"], "status": "self_assessed", "assessedOn": "2026-10-01"}), 201)
    return p, v, c, r


pa, va, ca, ra = programme(sa, schools[0]["id"])
pb, vb, cb, rb = programme(sb, schools[1]["id"])

# A round opened for the dossier is "in progress": no validity, no verdict, and it never displaces a recorded result.
ROUNDS = f"/api/accreditation/programs/{pa['id']}/accreditations"
check(sa.post(ROUNDS, json={"frameworkId": framework["id"], "status": "in_progress", "assessedOn": "2026-11-01", "verdictRating": 4}), 400)
check(sa.post(ROUNDS, json={"frameworkId": framework["id"], "status": "in_progress", "assessedOn": "2026-11-01", "validUntil": "2031-11-01"}), 400)
open_round = check(sa.post(ROUNDS, json={"frameworkId": framework["id"], "status": "in_progress", "assessedOn": "2026-11-01"}), 201)
assert open_round["status"] == open_round["effectiveStatus"] == "in_progress", open_round
standing = check(sa.get(f"/api/accreditation/directory/universities/{schools[0]['id']}/programs?status=all"))["items"]
assert [x["accreditation"]["status"] for x in standing if x["program"]["id"] == pa["id"]] == ["self_assessed"], standing
check(sa.delete(f"/api/accreditation/program-accreditations/{open_round['id']}"), 204)
A = f"/api/accreditation/accreditations/{ra['id']}/evidences"
B = f"/api/accreditation/accreditations/{rb['id']}/evidences"


def upload(actor, root, title, code=None, requirement_ids=(), body=b"Quy che danh gia hoc phan.\n", status=201):
    data = {"title": title}
    if code is not None:
        data["code"] = code
    if requirement_ids:
        data["requirementIds"] = ",".join(str(r) for r in requirement_ids)
    return check(actor.post(root + "/documents", data=data, files={"file": (f"{tag}.txt", body, "text/plain")}), status)


# --- UC20/UC21: upload a real document under a SAR code and link it to requirement 4.1.
doc = upload(sa, A, "Quy chế đánh giá học phần", " h4.04.01.01 ", [requirements["4.1"]])
assert (doc["kind"], doc["status"], doc["code"]) == ("document", "active", "H4.04.01.01")
assert [(l["requirementCode"], l["source"], l["confirmed"]) for l in doc["requirements"]] == [("4.1", "manual", True)]
assert doc["fileName"] == f"{tag}.txt"
assert httpx.Client(base_url=BASE, headers=lecturer.headers, timeout=30).get(A + f"/{doc['id']}/original").content == b"Quy che danh gia hoc phan.\n"
upload(lecturer, A, "Not allowed", status=403)
check(lecturer.get(A + f"/{doc['id']}"))
check(student.get(A), 403)
check(student.get(f"/api/accreditation/accreditations/{ra['id']}/evidences/{doc['id']}"), 403)
check(sb.get(A), (403, 404))
check(sb.get(A + f"/{doc['id']}"), (403, 404))
upload(sa, A, "Same code twice", "H4.04.01.01", status=409)
upload(sa, A, "Bad code", "H4 04", status=400)
upload(sa, A, "Requirement of another framework", None, [999999], status=400)
upload(sb, B, "Same code in another round is fine", "H4.04.01.01")

# Evidence may be a photo or a scan. The bytes must carry the image signature, and the knowledge base never lists it.
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==")
photo = check(sa.post(A + "/documents", data={"title": "Ảnh phòng thí nghiệm"}, files={"file": (f"{tag}-phòng lab.png", PNG, "image/png")}), 201)
assert (photo["kind"], photo["fileName"]) == ("document", f"{tag}-phòng lab.png"), photo
assert httpx.Client(base_url=BASE, headers=lecturer.headers, timeout=30).get(A + f"/{photo['id']}/original").content == PNG
check(sa.post(A + "/documents", data={"title": "Đổi đuôi"}, files={"file": (f"{tag}.png", b"%PDF-1.4 not a picture", "image/png")}), 400)
check(sa.post(A + "/documents", data={"title": "Vector"}, files={"file": (f"{tag}.svg", b"<svg/>", "image/svg+xml")}), 400)
kb = check(sa.get("/api/knowledge/documents"))
assert photo["documentId"] not in {item["document"]["id"] for item in kb}, "evidence photos stay out of the knowledge base"
assert doc["documentId"] in {item["document"]["id"] for item in kb}, "text evidence is still listed"

# --- Lưu ý 2: a temporary sar_excerpt is its own layer-3 record; a real document replaces it.
with psycopg.connect(DATABASE, autocommit=True) as db:
    excerpt_id = db.execute(
        """INSERT INTO accreditation.evidences(accreditation_id, code, title, kind, status, excerpt_text, locator, created_by, school_id)
           VALUES (%s, 'H4.04.02.01', 'Rubric (trích SAR)', 'sar_excerpt', 'temporary', 'SAR: các học phần có rubric...', 'Trang 41', 1, %s) RETURNING id""",
        (ra["id"], schools[0]["id"])).fetchone()[0]
    db.execute("INSERT INTO accreditation.requirement_evidence_links(requirement_id, evidence_id, source, confirmed, school_id) VALUES (%s, %s, 'llm', false, %s)",
               (requirements["4.2"], excerpt_id, schools[0]["id"]))
assert check(sa.get(A, params={"kind": "sar_excerpt"}))["items"][0]["status"] == "temporary"
rubric = upload(sa, A, "Rubric đánh giá", "H4.04.02.01")
assert [(l["requirementCode"], l["source"], l["confirmed"]) for l in rubric["requirements"]] == [("4.2", "llm", False)]
old = check(sa.get(A + f"/{excerpt_id}"))
assert (old["status"], old["supersededById"]) == ("superseded", rubric["id"])
assert all(e["id"] != excerpt_id for e in check(sa.get(A))["items"])  # live records only by default
assert any(e["id"] == excerpt_id for e in check(sa.get(A, params={"status": "all"}))["items"])
confirmed = check(sa.post(A + f"/{rubric['id']}/requirements/{requirements['4.2']}/confirm"))
assert confirmed["requirements"][0]["confirmed"] is True
check(lecturer.post(A + f"/{rubric['id']}/requirements/{requirements['4.2']}/confirm"), 403)
check(sa.put(A + f"/{excerpt_id}", json={"title": "edit history", "code": None, "summary": None}), 409)

# --- UC23 search and UC22 course links.
assert [e["id"] for e in check(lecturer.get(A, params={"requirementId": requirements["4.2"]}))["items"]] == [rubric["id"]]
assert [e["id"] for e in check(sa.get(A, params={"q": "quy chế"}))["items"]] == [doc["id"]]
assert [e["fileName"] for e in check(sa.get(A, params={"q": "quy chế"}))["items"]] == [f"{tag}.txt"]  # lists carry the file name too
assert check(sa.get(A, params={"code": "h4.04.02.01"}))["totalItems"] == 1
check(sa.get(A, params={"kind": "video"}), 400)
linked = check(sa.put(A + f"/{doc['id']}/courses/{ca['id']}", params={"versionId": va["id"]}))
assert linked["programCourseIds"] == [ca["id"]]
assert [e["id"] for e in check(sa.get(A, params={"programCourseId": ca["id"]}))["items"]] == [doc["id"]]
check(sa.put(A + f"/{doc['id']}/courses/{cb['id']}", params={"versionId": vb["id"]}), (400, 403, 404))
check(sa.put(A + f"/{doc['id']}/courses/{ca['id']}"), 400)
check(sa.delete(A + f"/{doc['id']}/courses/{ca['id']}"))

# --- Edges and metadata.
more = check(sa.put(A + f"/{doc['id']}/requirements/{requirements['4.3']}"))
assert {l["requirementCode"] for l in more["requirements"]} == {"4.1", "4.3"}
check(sa.delete(A + f"/{doc['id']}/requirements/{requirements['4.3']}"))
check(sa.put(A + f"/{doc['id']}/requirements/999999"), 404)
check(sa.put(A + f"/{doc['id']}/claims/999999"), 404)
check(sa.put(A + f"/{doc['id']}", json={"title": "Quy chế đánh giá (2025)", "code": "H4.04.02.01", "summary": None}), 409)
renamed = check(sa.put(A + f"/{doc['id']}", json={"title": "Quy chế đánh giá (2025)", "code": "H4.04.01.02", "summary": "Bản hiệu lực 2025"}))
assert (renamed["title"], renamed["code"], renamed["summary"]) == ("Quy chế đánh giá (2025)", "H4.04.01.02", "Bản hiệu lực 2025")

# --- Dossier history is kept: disable instead of delete; a round with evidence cannot be deleted.
check(sa.post(A + f"/{doc['id']}/disable"), 204)
assert check(sa.get(A + f"/{doc['id']}"))["status"] == "disabled"
check(sa.put(A + f"/{doc['id']}/requirements/{requirements['4.4']}"), 409)
gone = check(sa.delete(f"/api/accreditation/program-accreditations/{ra['id']}"), 409)
assert gone["code"] == "accreditation_has_dossier"

# --- Phase 4: lms_data generated from the academic module, linked straight to AUN requirements (layer 1 → 3).
L = A + "/lms"
root = f"/api/curriculum/program-versions/{va['id']}"
cp = root + f"/courses/{ca['id']}"
check(sa.post(L, json={"source": "plo_catalog", "versionId": vb["id"]}), (400, 403, 404))
check(sa.post(L, json={"source": "grades_raw", "versionId": va["id"]}), 400)
check(sa.post(L, json={"source": "outcome_snapshot", "versionId": va["id"]}), 400)
check(sa.post(L, json={"source": "course_list", "versionId": va["id"], "snapshotId": str(uuid.uuid4())}), 400)
check(lecturer.post(L, json={"source": "plo_catalog", "versionId": va["id"]}), 403)


def links(evidence):
    return {(l["requirementCode"], l["source"], l["confirmed"]) for l in evidence["requirements"]}


def payload(actor, evidence):
    return check(actor.get(A + f"/{evidence['id']}/payload"))


empty = check(sa.post(L, json={"source": "plo_catalog", "versionId": va["id"]}), 201)
assert (empty["kind"], empty["status"], empty["lmsSource"], len(empty["sha256"])) == ("lms_data", "active", "plo_catalog", 64)
assert links(empty) == {("1.1", "lms_rule", False), ("1.3", "lms_rule", False), ("2.1", "lms_rule", False)}
assert payload(lecturer, empty)["plos"] == []
assert check(sa.post(L, json={"source": "plo_catalog", "versionId": va["id"]}), 201)["id"] == empty["id"]  # unchanged data: no new copy
check(student.get(A + f"/{empty['id']}/payload"), 403)

plo = check(sa.post(root + "/plos", json={"code": "PLO1", "statement": "Apply software engineering knowledge effectively", "levelCode": None}), 201)
clo = check(sa.post(cp + "/clos", json={"code": "CLO1", "statement": "Apply testing knowledge effectively", "levelCode": None}), 201)
course_plo = check(sa.post(cp + "/plo-mappings", json={"ploId": plo["id"], "weightCode": "X", "progressionCode": "I", "fit": None, "fitReason": None}), 201)
check(sa.post(cp + f"/clos/{clo['id']}/plo-mappings", json={"coursePloId": course_plo["id"]}), 201)
scheme = check(sa.put(cp + "/assessment-scheme", json={"revision": 0, "components": [
    {"code": "A", "name": "Process", "kind": "process", "weight": 40, "maxScore": 10, "clos": {"CLO1": 100}},
    {"code": "B", "name": "Final", "kind": "final", "weight": 60, "maxScore": 10, "clos": {"CLO1": 100}}]}))

plos = check(sa.post(L, json={"source": "plo_catalog", "versionId": va["id"]}), 201)
assert plos["id"] != empty["id"] and [p["code"] for p in payload(sa, plos)["plos"]] == ["PLO1"]
old = check(sa.get(A + f"/{empty['id']}"))
assert (old["status"], old["supersededById"]) == ("superseded", plos["id"])
assert [e["id"] for e in check(sa.get(A, params={"kind": "lms_data"}))["items"]] == [plos["id"]]
matrix = check(sa.post(L, json={"source": "clo_plo_matrix", "versionId": va["id"]}), 201)
assert {c for c, _, _ in links(matrix)} == {"1.2", "2.2", "2.4"}
m = payload(sa, matrix)
assert (m["cloPlo"], m["closWithoutPlo"]) == ([{"courseCode": "900111", "cloCode": "CLO1", "ploCode": "PLO1"}], [])
courses = check(sa.post(L, json={"source": "course_list", "versionId": va["id"]}), 201)
assert payload(sa, courses)["totalCredits"] == 3
assessment = check(sa.post(L, json={"source": "assessment_scheme", "versionId": va["id"]}), 201)
a = payload(sa, assessment)["courses"][0]
assert (a["totalWeight"], [c["code"] for c in a["components"]], a["unassessedClos"]) == (100, ["A", "B"], [])
# A reviewer confirms the catalogue edge; the requirement filter then finds the LMS evidence.
check(sa.post(A + f"/{assessment['id']}/requirements/{requirements['4.1']}/confirm"))
assert assessment["id"] in [e["id"] for e in check(sa.get(A, params={"requirementId": requirements["4.1"]}))["items"]]

# Official CLO/PLO snapshot: published grades of a real class.
uni = f"/api/curriculum/universities/{schools[0]['id']}"
faculty = check(sa.post(uni + "/org-units", json={"kind": "faculty", "code": "IT", "name": "IT faculty", "parentId": None}))
dept = check(sa.post(uni + "/org-units", json={"kind": "department", "code": "SE", "name": "Software department", "parentId": faculty["id"]}))
check(sa.put(f"/api/curriculum/programs/{pa['id']}/faculty", json={"orgUnitId": faculty["id"]}), 204)
teacher_id = user_ids[id(lecturer)]
check(sa.put(f"/api/admin/users/{teacher_id}/course-assignments", json={"ids": [ca["id"]]}), 204)
check(sa.put(cp + "/catalog", json={"departmentId": dept["id"], "countsTowardGpa": True}), 204)
check(sa.put(f"/api/curriculum/lecturers/{teacher_id}", json={"lecturerCode": "L001", "departmentId": dept["id"], "academicTitle": None, "degree": None}))
check(sa.post(root + "/publish"))
offering = check(sa.post(root + "/offerings", json={"programCourseId": ca["id"], "academicPeriod": "2026-2027-HK1", "groupName": "N01",
                                                   "lecturers": [{"userId": teacher_id, "role": "main"}]}))
op = root + f"/offerings/{offering['id']}"
for i, scores in ((1, {"A": 8, "B": 6}), (2, {"A": 4, "B": 3})):
    e = check(sa.post(op + "/students", json={"studentCode": f"{tag}S{i}", "fullName": f"Sinh vien {tag} {i}", "academicPeriod": "2026-2027-HK1"}))
    check(lecturer.put(op + f"/students/{e['id']}/grades", json={"revision": e["revision"], "schemeRevision": scheme["revision"],
                                                                 "scores": scores, "reason": None, "specialMark": None}))
check(lecturer.post(op + "/grades/submit", json={"reason": None}))
check(sa.post(op + "/grades/publish", json={"reason": None}))
preview = check(sa.post(root + "/outcome-snapshots", json={"versionId": va["id"], "offeringId": offering["id"], "preview": True}))
assert check(sa.post(L, json={"source": "outcome_snapshot", "versionId": va["id"], "snapshotId": preview["id"]}), 409)["code"] == "snapshot_not_official"
check(sa.post(L, json={"source": "outcome_snapshot", "versionId": va["id"], "snapshotId": str(uuid.uuid4())}), 404)
official = check(sa.post(root + "/outcome-snapshots", json={"versionId": va["id"], "offeringId": offering["id"], "preview": False}))
outcome = check(sa.post(L, json={"source": "outcome_snapshot", "versionId": va["id"], "snapshotId": official["id"]}), 201)
assert {c for c, _, _ in links(outcome)} == {"1.5", "4.5"}
o = payload(sa, outcome)
assert o["snapshot"]["id"] == official["id"] and o["snapshot"]["status"] == "official"
assert [(c["courseCode"], c["code"], c["evaluated"], c["achieved"]) for c in o["clos"]] == [("900111", "CLO1", 2, 1)]
gpa = check(sa.post(L, json={"source": "gpa_summary", "versionId": va["id"], "snapshotId": official["id"]}), 201)
g = payload(sa, gpa)
assert [(p["period"], p["students"]) for p in g["periods"]] == [("2026-2027-HK1", 2)]
for frozen in (o, g):  # evidence holds aggregates, never students
    text = str(frozen)
    assert f"{tag}S1" not in text and f"Sinh vien {tag}" not in text

# --- Phase 3: AI SAR check. Needs the AI service wired to tests/contracts/fake_llm.py (deterministic, no paid calls).
S = f"/api/accreditation/accreditations/{ra['id']}/sars"
# A SAR with its own outline (Markdown headings, like DOCX heading styles) and a table under 1.2.
SAR_TEXT = """# BÁO CÁO TỰ ĐÁNH GIÁ CHƯƠNG TRÌNH ĐÀO TẠO
## Phần 1. Tổng quan
Giới thiệu khoa và chương trình.
# Tiêu chuẩn 1. Kết quả học tập mong đợi
## Tiêu chí 1.1. Kết quả học tập mong đợi được xây dựng phù hợp
CTĐT công bố PLO trên website khoa [H1.01.01.01].
## Tiêu chí 1.2. Chuẩn đầu ra học phần tương thích với PLO
Ma trận CLO–PLO được rà soát hằng năm [H1.01.02.01].

| Năm | Số học phần |
| --- | --- |
| 2025 | 42 |
# Tiêu chuẩn 4. Đánh giá người học
## Tiêu chí 4.2. Quy định đánh giá được công bố
Rubric chấm bài được công bố cho sinh viên [H4.04.02.01].
Quy chế học vụ được phổ biến đầu khóa [H1.01.01.01].
""".encode()


def upload_sar(actor, status=202):
    return check(actor.post(S, data={"title": "SAR CTĐT 2026"}, files={"file": (f"{tag}-Báo cáo tự đánh giá.md", SAR_TEXT, "text/markdown")}), status)


def wait(sar_id, done=("outlined", "failed", "sectioned"), actor=None, root=None):
    import time
    for _ in range(90):
        sar = check((actor or sa).get((root or S) + f"/{sar_id}"))
        if sar["status"] in done:
            return sar
        time.sleep(1)
    raise AssertionError(f"SAR {sar_id} still {sar['status']}")


upload_sar(lecturer, 403)
check(sa.post(S, data={"title": "Ảnh"}, files={"file": ("sar.png", PNG, "image/png")}), 400)  # a SAR is a text document
check(student.get(S), 403)
sar = upload_sar(sa)
assert (sar["status"], sar["title"], sar["fileName"]) == ("uploaded", "SAR CTĐT 2026", f"{tag}-Báo cáo tự đánh giá.md")
check(sb.get(S + f"/{sar['id']}"), (403, 404))
O = S + f"/{sar['id']}/outline"

# Steps 1–2: the outline the SAR itself carries, each node with a suggested AUN-QA place (no LLM involved).
sar = wait(sar["id"])
assert (sar["status"], sar["outlineSource"], sar["nodeCount"], sar["unreviewedNodeCount"]) == ("outlined", "heading", 7, 7), sar
nodes = check(lecturer.get(O))
assert [(n["level"], n["suggestedKind"], n["suggestedCode"]) for n in nodes] == [
    (1, "none", None), (2, "none", None), (1, "criterion", "1"), (2, "requirement", "1.1"), (2, "requirement", "1.2"),
    (1, "criterion", "4"), (2, "requirement", "4.2")], nodes
assert all(n["confidence"] >= 0.8 for n in nodes[2:]) and all(n["kind"] is None for n in nodes)
check(student.get(O), 403)
check(sb.get(O), (403, 404))

# Step 3: a person confirms every node. High-confidence suggestions first, the rest one by one.
check(lecturer.post(O + "/accept", json={}), 403)
accepted = check(sa.post(O + "/accept", json={}))
assert [n["kind"] for n in accepted] == [None, None, "criterion", "requirement", "requirement", "criterion", "requirement"]
check(sa.post(O + "/confirm"), 409)  # two nodes are not reviewed yet
check(sa.put(O + f"/{nodes[0]['id']}", json={"kind": "requirement", "requirementId": 999999}), 400)  # not of this framework
check(sa.put(O + f"/{nodes[0]['id']}", json={"kind": "none", "criterionId": nodes[2]["suggestedCriterionId"]}), 400)  # "none" names no criterion
check(lecturer.put(O + f"/{nodes[0]['id']}", json={"kind": "none"}), 403)
first = check(sa.put(O + f"/{nodes[0]['id']}", json={"kind": "none"}))
assert (first["kind"], first["reviewedBy"] is not None) == ("none", True)
check(sa.put(O + f"/{nodes[1]['id']}", json={"kind": "requirement", "requirementId": requirements["4.1"]}))  # a person may disagree…
check(sa.put(O + f"/{nodes[1]['id']}", json={"kind": "none"}))  # …and change their mind
check(sa.post(O + "/confirm"), 202)
check(sa.put(O + f"/{nodes[1]['id']}", json={"kind": "merge"}), 409)  # the mapping is closed once confirmed

# Step 4: the content cut at the confirmed outline: paragraphs, tables with their cells, pictures.
sar = wait(sar["id"], ("sectioned", "failed"))
assert sar["status"] == "sectioned" and sar["error"] is None, sar
assert "4.1" in sar["warning"]  # requirements the SAR has no content for are reported
assert [(x["id"], x["status"]) for x in check(lecturer.get(S))] == [(sar["id"], "sectioned")]
sections = check(lecturer.get(S + f"/{sar['id']}/sections"))
assert [(s["criterionCode"], s["requirementCode"]) for s in sections] == [("1", "1.1"), ("1", "1.2"), ("4", "4.2")]  # overview dropped
assert [(s["tableCount"], s["figureCount"], s["claimsStatus"]) for s in sections] == [(0, 0, None), (1, 0, None), (0, 0, None)]
full = check(lecturer.get(S + f"/{sar['id']}/sections/{sections[0]['id']}"))
assert "[H1.01.01.01]" in full["text"] and [b["kind"] for b in full["blocks"]] == ["text"]
table_section = check(lecturer.get(S + f"/{sar['id']}/sections/{sections[1]['id']}"))
assert [(b["kind"], b["label"]) for b in table_section["blocks"]] == [("text", None), ("table", "Bảng 1")]
assert table_section["blocks"][1]["rows"] == [["Năm", "Số học phần"], ["2025", "42"]]
assert "Năm" not in table_section["blocks"][0]["text"]  # the table is not read as text
check(lecturer.get(S + f"/{sar['id']}/blocks/{table_section['blocks'][1]['id']}/image"), 404)  # a table has no picture
check(sa.post(O + "/reopen"), 200)  # no claim yet: the mapping can be reopened…
assert wait(sar["id"])["status"] == "outlined" and check(lecturer.get(S + f"/{sar['id']}/sections")) == []
check(sa.post(O + "/confirm"), 202)  # …and confirmed again
sar = wait(sar["id"], ("sectioned", "failed"))
sections = check(lecturer.get(S + f"/{sar['id']}/sections"))
assert len(sections) == 3
# The original file, for checking a table or the layout: SAR readers only, sent as a download.
original = lecturer.get(S + f"/{sar['id']}/original")
check(original)
assert original.content == SAR_TEXT and original.headers["content-type"] == "application/octet-stream", original.headers
assert original.headers.get("x-content-type-options") == "nosniff" and original.headers.get("cache-control") == "no-store"
check(sb.get(S + f"/{sar['id']}/original"), (403, 404))
check(student.get(S + f"/{sar['id']}/original"), 403)


# Knowledge base ingestion (SV4 side of the RAG split): evidence documents and the confirmed SAR cut are indexed by
# themselves, a photo is not, and a revoked source leaves the index (contract docs/meeting-notes/2026-11-28-…).
def knowledge(document_id):
    with psycopg.connect(DATABASE) as conn:
        job = conn.execute("select status, source_kind, chunk_count, dimensions from accreditation.knowledge_jobs where document_id = %s",
                           (document_id,)).fetchone()
        chunks = conn.execute("select section, requirement_codes, locator, text from accreditation.knowledge_chunks where document_id = %s order by ordinal",
                              (document_id,)).fetchall()
    return job, chunks


def indexed(document_id, done=("ready", "failed")):
    import time
    for _ in range(90):
        job, chunks = knowledge(document_id)
        if job and job[0] in done:
            return job, chunks
        time.sleep(1)
    raise AssertionError(f"document {document_id} not indexed: {knowledge(document_id)[0]}")


kb_doc = upload(sa, A, "Quy định công bố chuẩn đầu ra", body="Quy định công bố chuẩn đầu ra của chương trình đào tạo trên website khoa.\n".encode())
assert knowledge(photo["documentId"])[0] is None  # a photo has no text for the index
if os.getenv("SMOKE_NO_LLM") == "1":
    assert knowledge(kb_doc["documentId"])[0][0] == "queued"  # waits for an embedding key, nothing fails
else:
    job, chunks = indexed(kb_doc["documentId"])
    assert job == ("ready", "evidence", 1, 8), job
    assert chunks[0][0] is None and "chuẩn đầu ra" in chunks[0][3]
    assert check(sa.get(A + f"/{kb_doc['id']}"))["knowledgeStatus"] == "ready"
    sar_job, sar_chunks = indexed(sar["documentId"])
    assert sar_job[:2] == ("ready", "sar") and [c[0] for c in sar_chunks] == ["Tiêu chí 1.1", "Tiêu chí 1.2", "Tiêu chí 4.2"], sar_chunks
    assert [c[1] for c in sar_chunks] == [["1.1"], ["1.2"], ["4.2"]]
    assert "| 2025 | 42 |" in sar_chunks[1][3] and "Tiêu chí 1.2" in sar_chunks[1][3]  # the table is in its requirement's chunk
    assert check(lecturer.get(S + f"/{sar['id']}"))["knowledgeStatus"] == "ready"
    # Reopening the outline takes the old cut out of the index; the next confirmed cut is indexed again.
    check(sa.post(O + "/reopen"), 200)
    assert knowledge(sar["documentId"])[0][0] == "disabled" and knowledge(sar["documentId"])[1] == []
    wait(sar["id"])
    check(sa.post(O + "/confirm"), 202)
    sar = wait(sar["id"], ("sectioned", "failed"))
    sections = check(lecturer.get(S + f"/{sar['id']}/sections"))
    assert indexed(sar["documentId"])[0][0] == "ready"
    # A disabled evidence leaves the knowledge base: the chatbot can no longer cite it.
    check(sa.post(A + f"/{kb_doc['id']}/disable"), 204)
    assert knowledge(kb_doc["documentId"]) == (("disabled", "evidence", 0, 8), [])

# Step 6: the AI analyses a requirement when a person asks for it.
if os.getenv("SMOKE_NO_LLM") == "1":
    refused = sa.post(S + f"/{sar['id']}/sections/{sections[0]['id']}/analyze")
    check(refused, 503)
    assert "LLM_API_KEY" in refused.json()["detail"], refused.text
    assert check(sa.get(S + f"/{sar['id']}/claims")) == []
    check(sa.post(S + f"/{sar['id']}/analyze-all"), 503)
    plain = upload(sa, A, "Quy chế không phân tích được")
    check(sa.post(A + f"/{plain['id']}/analyze"), 503)
    print(f"PASS evidence smoke without LLM: {checks} HTTP checks")
    raise SystemExit(0)
check(lecturer.post(S + f"/{sar['id']}/sections/{sections[0]['id']}/analyze"), 403)
for section in sections:
    assert check(sa.post(S + f"/{sar['id']}/sections/{section['id']}/analyze"), 202)["claimsStatus"] == "queued"
sar = wait(sar["id"], ("sectioned", "failed"))
assert sar["status"] == "sectioned", sar
assert (sar["model"], sar["promptVersion"]) == ("fake-sar-model", "sar-claims/1")
assert [s["claimsStatus"] for s in check(lecturer.get(S + f"/{sar['id']}/sections"))] == ["done", "done", "done"]
check(sa.post(O + "/reopen"), 409)  # claims pin the cut
claims = check(lecturer.get(S + f"/{sar['id']}/claims"))
assert len(claims) == 4 and all("giải thưởng" not in c["text"] for c in claims)  # the invented claim was not grounded
by_code = {c["citedCodes"][0]: c for c in claims if c["quote"].startswith(("CTĐT", "Ma trận", "Rubric"))}
plo_claim, matrix_claim, rubric_claim = by_code["H1.01.01.01"], by_code["H1.01.02.01"], by_code["H4.04.02.01"]
assert plo_claim["requirementCodes"] == ["1.1"] and plo_claim["status"] == "proposed", plo_claim


def edges(claim):
    return {(e["kind"], e["relation"], e["code"]) for e in claim["evidence"]}


# Lưu ý 2: a cited code without a real document becomes its own temporary sar_excerpt, pointing back to the claim.
assert ("sar_excerpt", "excerpt", "H1.01.01.01") in edges(plo_claim)
assert ("lms_data", "matched", None) in edges(plo_claim)  # topic PLO → plo_catalog evidence of phase 4
assert ("sar_excerpt", "excerpt", "H1.01.02.01") in edges(matrix_claim)
assert ("document", "cited", "H4.04.02.01") in edges(rubric_claim)  # the real rubric document of phase 2 is cited
rules_claim = next(c for c in claims if c["quote"].startswith("Quy chế"))
assert ("sar_excerpt", "cited", "H1.01.01.01") in edges(rules_claim)  # one excerpt per code, shared by later claims
excerpts = check(sa.get(A, params={"kind": "sar_excerpt"}))["items"]
assert sorted(e["code"] for e in excerpts) == ["H1.01.01.01", "H1.01.02.01"]
assert next(e for e in excerpts if e["code"] == "H1.01.01.01")["originClaimId"] == plo_claim["id"]
assert len(check(lecturer.get(S + f"/{sar['id']}/claims", params={"requirementId": requirements["4.2"]}))) == 2

# Phase 3b: the SAR check against the rubric runs with the claims of each analysed section. Fake model: the first
# checkpoint is addressed by one real and one invented quote, the last "addressed" by an invented quote only, the rest missing.
C = S + f"/{sar['id']}/checks"
F = S + f"/{sar['id']}/findings"
USAGE = f"/api/accreditation/accreditations/{ra['id']}/ai-usage"
check(student.get(C), 403)
check(sb.get(C), (403, 404))
rubric_checks = {c["requirementCode"]: c for c in check(lecturer.get(C))}
assert sorted(rubric_checks) == ["1.1", "1.2", "4.2"], list(rubric_checks)
c11 = rubric_checks["1.1"]
assert (c11["status"], c11["model"], c11["promptVersion"], c11["rubricVersion"]) == ("done", "fake-sar-model", "sar-rubric/1", "aun4-rubric/1"), c11
assert [f["aiStatus"] for f in c11["findings"]] == ["addressed", "missing", "unclear"], c11["findings"]
assert [len(f["quotes"]) for f in c11["findings"]] == [1, 0, 0]  # invented quotes are never stored
assert c11["droppedQuotes"] == 2 and (c11["counts"]["total"], c11["counts"]["addressed"], c11["counts"]["unclear"]) == (3, 1, 1)
quote = c11["findings"][0]["quotes"][0]
assert quote["text"].startswith("CTĐT công bố PLO") and quote["blockId"] is not None, quote
assert [f["aiStatus"] for f in rubric_checks["1.2"]["findings"]] == ["addressed", "unclear"]
spent = {u["operation"]: u for u in check(lecturer.get(USAGE))}
assert (spent["rubric"]["records"], spent["claims"]["records"]) == (3, 3) and spent["rubric"]["inputTokens"] > 0, spent
check(student.get(USAGE), 403)
# The reviewer's verdict is kept apart from the AI's; "unclear" is the AI's only.
unclear = c11["findings"][2]
check(lecturer.put(F + f"/{unclear['id']}/review", json={"status": "missing"}), 403)
check(sa.put(F + f"/{unclear['id']}/review", json={"status": "unclear"}), 400)
reviewed = check(sa.put(F + f"/{unclear['id']}/review", json={"status": "addressed", "note": "Có trong phụ lục 3"}))
f3 = reviewed["findings"][2]
assert (f3["aiStatus"], f3["reviewerStatus"], f3["effectiveStatus"], f3["reviewerNote"]) == ("unclear", "addressed", "addressed", "Có trong phụ lục 3")
assert (reviewed["counts"]["addressed"], reviewed["counts"]["reviewed"]) == (2, 1)
check(sa.put(F + "/999999/review", json={"status": "missing"}), 404)

# Review: accepted claims survive a new analysis; proposed ones are regenerated without duplicating claims or excerpts.
check(lecturer.post(S + f"/{sar['id']}/claims/{plo_claim['id']}/review", json={"status": "accepted"}), 403)
check(sa.post(S + f"/{sar['id']}/claims/{plo_claim['id']}/review", json={"status": "maybe"}), 400)
assert check(sa.post(S + f"/{sar['id']}/claims/{plo_claim['id']}/review", json={"status": "accepted"}))["status"] == "accepted"
check(sa.post(S + f"/{sar['id']}/process"), 409)  # only a failed SAR is retried
for section in sections[:2]:
    check(sa.post(S + f"/{sar['id']}/sections/{section['id']}/analyze"), 202)
sar = wait(sar["id"], ("sectioned", "failed"))
assert sar["status"] == "sectioned"
again = check(sa.get(S + f"/{sar['id']}/claims"))
assert len(again) == 4 and [c["status"] for c in again if c["id"] == plo_claim["id"]] == ["accepted"]
assert matrix_claim["id"] not in [c["id"] for c in again]  # proposed claims were regenerated
excerpts = check(sa.get(A, params={"kind": "sar_excerpt"}))["items"]
assert sorted(e["code"] for e in excerpts) == ["H1.01.01.01", "H1.01.02.01"]
new_matrix = next(c for c in again if c["quote"].startswith("Ma trận"))
assert next(e for e in excerpts if e["code"] == "H1.01.02.01")["originClaimId"] == new_matrix["id"]  # orphan excerpt adopted
# The rubric input (section text, checkpoints, model, prompt) did not change: no new model call, the reviewer's verdict stays.
spent = {u["operation"]: u for u in check(lecturer.get(USAGE))}
assert (spent["rubric"]["records"], spent["claims"]["records"]) == (3, 5), spent
assert next(c for c in check(lecturer.get(C)) if c["requirementCode"] == "1.1")["findings"][2]["reviewerStatus"] == "addressed"

# Analyse-all: nothing left to queue; the 50 requirements the SAR has no part for are recorded as missing without the model.
check(lecturer.post(S + f"/{sar['id']}/analyze-all"), 403)
everything = check(sa.post(S + f"/{sar['id']}/analyze-all"), 202)
assert (everything["queuedSections"], everything["noSectionRequirements"]) == (0, 50), everything
all_checks = check(lecturer.get(C))
assert len(all_checks) == 53 and sum(c["status"] == "no_section" for c in all_checks) == 50
assert all(f["aiStatus"] == "missing" and not f["quotes"] for c in all_checks if c["status"] == "no_section" for f in c["findings"])
assert sum(len(c["findings"]) for c in all_checks) == 115
# The export re-checks every stored quote against the section text; the CSV is for a spreadsheet.
export = check(lecturer.get(C + "/export"))
assert len(export["requirements"]) == 53 and sum(r["sectionText"] is not None for r in export["requirements"]) == 3
flat = lambda value: " ".join(value.split()).lower()
for r in export["requirements"]:
    for f in r["findings"]:
        for q in f["quotes"]:
            assert flat(q["text"]) in flat(r["sectionText"]), (r["requirementCode"], q)
table = lecturer.get(C + "/export", params={"format": "csv"})
check(table)
assert table.headers["content-type"].startswith("text/csv") and table.content.startswith('﻿"requirement"'.encode()), table.content[:80]
check(sb.get(C + "/export"), (403, 404))

# A real document under the cited code replaces the excerpt in layer 3; the claim (layer 2) is untouched.
real = upload(sa, A, "Biên bản rà soát ma trận CLO–PLO", "H1.01.02.01")
moved = next(c for c in check(sa.get(S + f"/{sar['id']}/claims")) if c["id"] == new_matrix["id"])
assert ("document", "cited", "H1.01.02.01") in edges(moved) and moved["text"] == new_matrix["text"]
assert any(e["evidenceId"] == real["id"] and not e["confirmed"] for e in moved["evidence"])

# LMS data generated after the SAR (here: for a new version of the programme) is linked to the claims that talk about it.
va2 = check(sa.post(f"/api/curriculum/programs/{pa['id']}/versions", json={"versionCode": "2027", "sourceVersionId": None}), 201)
fresh = check(sa.post(L, json={"source": "plo_catalog", "versionId": va2["id"]}), 201)
assert fresh["id"] != plos["id"]
assert {l["claimId"] for l in fresh["claims"] if l["relation"] == "matched" and not l["confirmed"]} >= {plo_claim["id"], new_matrix["id"]}

# A DOCX SAR of the other school: heading styles give the outline, and a picture (a PNG under ".jpg", as Word does) is cut out.
W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
document = (f'<w:document xmlns:w="{W}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" '
            'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><w:body>'
            '<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Tiêu chuẩn 7. Cơ sở vật chất</w:t></w:r></w:p>'
            '<w:p><w:pPr><w:pStyle w:val="Heading2"/></w:pPr><w:r><w:t>Tiêu chí 7.1. Nguồn lực cơ sở vật chất</w:t></w:r></w:p>'
            '<w:p><w:r><w:t>Phòng thí nghiệm được trang bị đầy đủ.</w:t></w:r></w:p>'
            '<w:p><w:r><w:drawing><a:blip r:embed="rId1"/></w:drawing></w:r></w:p>'
            '<w:p><w:pPr><w:pStyle w:val="Heading2"/></w:pPr><w:r><w:t>Tiêu chí 7.2. Phòng thí nghiệm</w:t></w:r></w:p>'
            '<w:p><w:r><w:t>Thiết bị được kiểm tra hằng năm.</w:t></w:r></w:p></w:body></w:document>')
package = io.BytesIO()
with zipfile.ZipFile(package, "w") as z:
    z.writestr("[Content_Types].xml", '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"/>')
    z.writestr("word/document.xml", document)
    z.writestr("word/styles.xml", f'<w:styles xmlns:w="{W}">' + "".join(
        f'<w:style w:styleId="Heading{n}"><w:name w:val="heading {n}"/></w:style>' for n in (1, 2)) + "</w:styles>")
    z.writestr("word/_rels/document.xml.rels", '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
               '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/image1.jpg"/></Relationships>')
    z.writestr("word/media/image1.jpg", PNG)
SB = f"/api/accreditation/accreditations/{rb['id']}/sars"
other = check(sb.post(SB, data={"title": "SAR DOCX"}, files={"file": ("SAR ngành khác.docx", package.getvalue(),
              "application/vnd.openxmlformats-officedocument.wordprocessingml.document")}), 202)
other = wait(other["id"], actor=sb, root=SB)
assert (other["status"], other["outlineSource"], other["nodeCount"]) == ("outlined", "heading", 3), other
check(sa.post(SB + f"/{other['id']}/outline/accept", json={"minConfidence": 0}), (403, 404))  # another school's SAR
check(sb.post(SB + f"/{other['id']}/outline/accept", json={"minConfidence": 0}))
check(sb.post(SB + f"/{other['id']}/outline/confirm"), 202)
other = wait(other["id"], ("sectioned", "failed"), sb, SB)
assert other["status"] == "sectioned", other
parts = check(sb.get(SB + f"/{other['id']}/sections"))
assert [(p["requirementCode"], p["figureCount"]) for p in parts] == [("7.1", 1), ("7.2", 0)]
blocks = check(sb.get(SB + f"/{other['id']}/sections/{parts[0]['id']}"))["blocks"]
assert [(b["kind"], b["label"], b["contentType"]) for b in blocks] == [("text", None, None), ("image", "Hình 1", "image/png")]
picture = sb.get(SB + f"/{other['id']}/blocks/{blocks[1]['id']}/image")
check(picture)
assert picture.content == PNG and picture.headers["content-type"] == "application/octet-stream", picture.headers
assert picture.headers.get("x-content-type-options") == "nosniff"
for outsider in (sa, lecturer, student):
    check(outsider.get(SB + f"/{other['id']}/blocks/{blocks[1]['id']}/image"), (403, 404))
check(sa.get(S + f"/{sar['id']}/blocks/{blocks[1]['id']}/image"), 404)  # not a block of this SAR

# --- Phase 5: UC24 gap analysis over the graph, and the AI Evidence Assistant.
G = f"/api/accreditation/accreditations/{ra['id']}"
check(student.get(G + "/gap"), 403)
check(sb.get(G + "/gap"), (403, 404))
gap = check(lecturer.get(G + "/gap"))
assert (gap["sar"]["id"], gap["programCode"], gap["frameworkCode"]) == (sar["id"], "IT", "AUN-QA-PROGRAMME")
reqs = {r["code"]: r for c in gap["criteria"] for r in c["requirements"]}
assert len(reqs) == 53 and len(gap["criteria"]) == 8
assert reqs["4.2"]["status"] == "covered"     # SAR claim + rubric document confirmed in phase 2
assert reqs["1.1"]["status"] == "sar_only"    # SAR claim, but the PLO data link is not reviewed yet
assert reqs["4.1"]["status"] == "data_only"   # SAR is silent; the assessment scheme (confirmed in phase 4) exists
assert reqs["7.1"]["status"] == "empty"
s = gap["summary"]
assert s["covered"] + s["sarOnly"] + s["dataOnly"] + s["empty"] == 53 and s["pendingReview"] > 0
# The rubric is reported next to the gap status: 1.1 has the reviewer's "addressed" plus the AI's, 1.2 and 4.2 one each.
assert (s["rubricChecked"], s["checkpointsTotal"], s["checkpointsAddressed"]) == (53, 115, 4), s
assert (reqs["1.1"]["rubric"]["addressed"], reqs["1.1"]["rubric"]["reviewed"], reqs["7.1"]["rubric"]["checkStatus"]) == (2, 1, "no_section")
c1 = next(c for c in gap["criteria"] if c["code"] == "1")
assert {e["title"]: e["status"] for e in c1["expectations"]}["Programme and course specifications"] == "present"
assert {e["title"]: e["status"] for e in c1["expectations"]}["Stakeholder input"] == "manual"
c8 = next(c for c in gap["criteria"] if c["code"] == "8")
assert all(e["status"] == "manual" for e in c8["expectations"])
check(sa.post(A + f"/{plos['id']}/requirements/{requirements['1.1']}/confirm"))
assert {r["code"]: r for c in check(sa.get(G + "/gap"))["criteria"] for r in c["requirements"]}["1.1"]["status"] == "covered"

check(lecturer.post(G + f"/requirements/{requirements['4.2']}/suggestions"), 403)
check(sa.post(G + "/requirements/999999/suggestions"), 404)
advice = check(sa.post(G + f"/requirements/{requirements['4.2']}/suggestions"))
titles = [x["title"] for x in advice["suggestions"]]
assert advice["model"] == "fake-sar-model" and titles == ["Biên bản rà soát cho yêu cầu 4.2", "Báo cáo khảo sát các bên liên quan"], titles
assert advice["suggestions"][0]["expectation"] == "Sample of in-course assessment, project work, thesis, final examination, etc"
assert advice["suggestions"][1]["expectation"] is None  # not an entry of the AUN guide
# Evidence already in the store but not linked to 4.2 is offered to the model; an id it was never shown is dropped.
assert len(advice["matches"]) == 1 and advice["matches"][0]["evidenceId"] != 999999, advice["matches"]
store_ids = {e["id"] for e in check(sa.get(A, params={"kind": "real"}))["items"]}
linked_42 = {e["id"] for e in check(sa.get(A, params={"requirementId": requirements["4.2"]}))["items"]}
assert advice["matches"][0]["evidenceId"] in store_ids - linked_42

# AI Evidence Assistant on a document: summary, type and requirement proposals, kept apart from what a person wrote.
rules = upload(sa, A, "Quy chế phúc khảo 2026", body="Quy chế phúc khảo bài thi của trường.\nSinh viên được phúc khảo trong 10 ngày.\n".encode())
check(lecturer.post(A + f"/{rules['id']}/analyze"), 403)
analysed = check(sa.post(A + f"/{rules['id']}/analyze"))
assert (analysed["aiStatus"], analysed["aiDocType"], analysed["docType"], analysed["summary"]) == ("done", "decision_regulation", None, None), analysed
assert analysed["aiSummary"].startswith("Tài liệu") and analysed["aiModel"] == "fake-sar-model"
proposed = [l for l in analysed["requirements"] if l["source"] == "llm"]
assert [(l["requirementCode"], l["confirmed"]) for l in proposed] == [("4.2", False)], proposed  # the invented match was dropped
assert "Quy chế phúc khảo bài thi" in proposed[0]["reason"]
rerun = check(sa.post(A + f"/{rules['id']}/analyze"))  # a new run replaces unconfirmed proposals without duplicating them
assert len([l for l in rerun["requirements"] if l["source"] == "llm"]) == 1
taken = check(sa.put(A + f"/{rules['id']}", json={"title": rules["title"], "code": None, "summary": rerun["aiSummary"], "docType": "decision_regulation"}))
assert (taken["docType"], taken["summary"]) == ("decision_regulation", rerun["aiSummary"])
check(sa.put(A + f"/{rules['id']}", json={"title": rules["title"], "code": None, "summary": None, "docType": "invoice"}), 400)
assert rules["id"] in [e["id"] for e in check(lecturer.get(A, params={"docType": "decision_regulation"}))["items"]]
check(sa.get(A, params={"docType": "invoice"}), 400)
photo = check(sa.post(A + "/documents", data={"title": "Ảnh phòng máy"}, files={"file": (f"{tag}.png", PNG, "image/png")}), 201)
assert check(sa.post(A + f"/{photo['id']}/analyze"))["aiStatus"] == "skipped"  # an image has no text for the model
check(sa.post(A + f"/{plos['id']}/analyze"), 409)  # LMS data is not a document
check(sb.post(A + f"/{rules['id']}/analyze"), (403, 404))
spent = {u["operation"]: u for u in check(lecturer.get(USAGE))}
assert set(spent) == {"claims", "rubric", "evidence", "suggestions"} and spent["evidence"]["records"] == 2, spent

if os.getenv("SMOKE_FIXTURE_OUT"):
    # Hand-off for tests/contracts/dossier_ui_smoke.py (same disposable stack).
    import json
    # A programme without any accreditation round, to start a dossier from the UI.
    fresh_programme = check(sa.post("/api/curriculum/programs", json={"universityId": schools[0]["id"], "code": "DS", "name": "Data science"}), 201)
    with open(os.environ["SMOKE_FIXTURE_OUT"], "w", encoding="utf-8") as out:
        json.dump({"password": "EvidenceSmoke456!", "accreditationId": ra["id"], "programId": pa["id"], "emptyProgramId": fresh_programme["id"],
                   "schoolAdminEmail": f"{tag}-admin-a@example.test".lower(), "lecturerEmail": f"{tag}-lecturer-a@example.test".lower(),
                   "studentEmail": f"{tag}-student-a@example.test".lower(), "requirements": requirements}, out)

print(f"PASS evidence smoke: {checks} HTTP checks")
