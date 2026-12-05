"""SYNTHETIC academic data for the CS programme of TRUONG-01: cohorts K67–K71, 3–4 home classes each, 40–50 students a class.

Nothing here is a real student, grade or class. Student codes start with "DEMO" and class names say "(dữ liệu giả lập)".
The result is deterministic (fixed seed) and obeys the same rules as the application: weights sum to 100 %, every
component maps 100 % to CLOs, totals/letters/points follow the school's grading policy, retakes follow failed attempts.

    python cs_academics.py load   --dsn postgresql://… --manifest m.json   # one transaction; refuses to load twice
    python cs_academics.py check  --dsn … --manifest m.json
    python cs_academics.py export --dsn … --manifest m.json --out data.xlsx
    python cs_academics.py remove --dsn … --manifest m.json                # deletes exactly what "load" created

Needs: psycopg[binary]; openpyxl for "export".
"""
import argparse
import json
import math
import os
import random
import sys
from collections import Counter, defaultdict
from datetime import datetime, timezone
from decimal import ROUND_HALF_UP, Decimal

import psycopg

SEED = 20261124
UNIVERSITY, PROGRAM = "TRUONG-01", "CS"
COHORTS = {67: (2022, 3), 68: (2023, 4), 69: (2024, 3), 70: (2025, 4), 71: (2026, 4)}  # intake year, home classes
CLASS_SIZE = (40, 50)
NOTE = "Dữ liệu giả lập K67–K71"

FAMILY = ["Nguyễn"] * 34 + ["Trần"] * 12 + ["Lê"] * 10 + ["Phạm"] * 8 + ["Hoàng"] * 5 + ["Vũ"] * 5 + ["Đặng"] * 3 + ["Bùi"] * 3 + ["Đỗ"] * 3 + ["Ngô"] * 2 + [
    "Dương", "Lý", "Đinh", "Phan", "Trịnh", "Hồ", "Mai", "Lương", "Cao", "Tạ", "Hà", "Chu"]
MALE_MIDDLE = ["Văn", "Đức", "Minh", "Quang", "Hữu", "Tuấn", "Anh", "Quốc", "Xuân", "Thành", "Công", "Đình", "Việt", "Bá", "Trung"]
MALE = ["An", "Anh", "Bảo", "Bình", "Chiến", "Công", "Cường", "Dũng", "Duy", "Đạt", "Đông", "Hải", "Hiếu", "Hoàng", "Huy", "Hưng", "Khang", "Khánh", "Kiên", "Lâm",
        "Linh", "Long", "Minh", "Nam", "Nghĩa", "Phong", "Phúc", "Quân", "Sơn", "Tài", "Thắng", "Thành", "Tiến", "Toàn", "Trung", "Trường", "Tuấn", "Tùng", "Việt", "Vinh"]
FEMALE_MIDDLE = ["Thị", "Thu", "Ngọc", "Phương", "Thanh", "Minh", "Khánh", "Hải", "Hà", "Diệu", "Bích"]
FEMALE = ["Anh", "Chi", "Dung", "Giang", "Hà", "Hạnh", "Hằng", "Hiền", "Hoa", "Hương", "Huyền", "Lan", "Linh", "Ly", "Mai", "My", "Nga", "Ngân", "Nhung", "Oanh",
          "Phương", "Quỳnh", "Thảo", "Thu", "Trang", "Uyên", "Vân", "Yến"]

# course kind → (mean, components: code, name, kind, weight, which CLOs: first | half | all)
SCHEMES = {
    "theory": [("CC", "Chuyên cần", "attendance", 10, "first"), ("GK", "Kiểm tra giữa kỳ", "midterm", 30, "half"), ("CK", "Thi cuối kỳ", "final", 60, "all")],
    "coding": [("CC", "Chuyên cần", "attendance", 10, "first"), ("TH", "Bài thực hành", "practice", 30, "half"), ("CK", "Thi cuối kỳ", "final", 60, "all")],
    "lab": [("TH", "Thực hành thí nghiệm", "practice", 40, "first"), ("BC", "Báo cáo và vấn đáp", "final", 60, "all")],
    "visit": [("QT", "Tham gia và nhật ký", "process", 40, "first"), ("BC", "Báo cáo thu hoạch", "final", 60, "all")],
    "project": [("TD", "Tiến độ thực hiện", "process", 40, "half"), ("BV", "Bảo vệ đồ án", "final", 60, "all")],
    "internship": [("DN", "Đánh giá của đơn vị thực tập", "practice", 40, "half"), ("BC", "Báo cáo thực tập", "final", 60, "all")],
    "thesis": [("HD", "Đánh giá của giảng viên hướng dẫn", "project", 40, "half"), ("BV", "Hội đồng bảo vệ", "final", 60, "all")],
}
TOPICS = [  # first match wins: keyword, scheme, mean of the ten-point total
    ("Đồ án tốt nghiệp", "thesis", 8.0), ("Thực tập tốt nghiệp", "internship", 8.2), ("Đồ án", "project", 7.5), ("Thí nghiệm", "lab", 7.6),
    ("Tham quan", "visit", 8.2), ("Nhập ngành", "visit", 8.0), ("Trí tuệ nhân tạo", "coding", 6.5), ("Học máy", "coding", 6.3), ("Thị giác", "coding", 6.4),
    ("ngôn ngữ tự nhiên", "coding", 6.5), ("Khai phá", "coding", 6.6), ("dữ liệu lớn", "coding", 6.7), ("Đại số", "theory", 6.2), ("iải tích", "theory", 6.1),
    ("Xác suất", "theory", 6.3), ("Toán rời rạc", "theory", 6.3), ("Vật lý", "theory", 6.3), ("mô hình tính toán", "theory", 6.2), ("Triết", "theory", 7.0),
    ("chính trị", "theory", 7.1), ("Tư tưởng", "theory", 7.3), ("Chủ nghĩa", "theory", 7.2), ("Lịch sử", "theory", 7.2), ("Pháp luật", "theory", 7.2),
    ("Tiếng Anh", "theory", 6.8), ("Kinh tế", "theory", 6.9), ("quản lý", "theory", 7.2), ("Quản lý", "theory", 7.2), ("Kiến trúc máy tính", "theory", 6.5),
    ("thuật toán", "coding", 6.4), ("Nguyên lý", "theory", 6.6), ("", "coding", 6.9)]
UNSCHEDULED_SEMESTER = 6  # "Công nghệ chuyển đổi số" carries no semester in the source curriculum


def course_kind(name: str) -> tuple[str, float]:
    return next((scheme, mean) for key, scheme, mean in TOPICS if key in name)


def period_of(intake: int, semester: int) -> str:
    """Two semesters a year; semester 7 (ten credits) in the summer of year 3, so nine semesters fit in four years."""
    year, part = {1: (0, "1"), 2: (0, "2"), 3: (1, "1"), 4: (1, "2"), 5: (2, "1"), 6: (2, "2"), 7: (2, "HE"), 8: (3, "1"), 9: (3, "2")}[semester]
    return f"{intake + year}-{intake + year + 1}-HK{part}"


def calendar(period: str) -> tuple[datetime, datetime]:
    """(opened, published) of a period."""
    year, part = int(period[:4]), period[12:]
    opened, published = {"1": ((year, 9, 6), (year + 1, 1, 25)), "2": ((year + 1, 2, 10), (year + 1, 7, 5)), "HE": ((year + 1, 7, 12), (year + 1, 8, 30))}[part]
    return datetime(*opened, 1, tzinfo=timezone.utc), datetime(*published, 3, tzinfo=timezone.utc)


def next_period(period: str) -> str:
    year, part = int(period[:4]), period[12:]
    return {"1": f"{year}-{year + 1}-HK2", "2": f"{year}-{year + 1}-HKHE", "HE": f"{year + 1}-{year + 2}-HK1"}[part]


def rounded(value: Decimal, decimals: int) -> Decimal:
    return value.quantize(Decimal(1).scaleb(-decimals), rounding=ROUND_HALF_UP)  # AwayFromZero, as GradeRules.Total


def shares(count: int) -> list[Decimal]:
    each = rounded(Decimal(100) / count, 2)
    return [each] * (count - 1) + [Decimal(100) - each * (count - 1)]


class Context:
    def __init__(self, conn):
        self.conn = conn
        q = lambda sql, *args: conn.execute(sql, args).fetchall()  # noqa: E731
        self.university = q("SELECT id FROM curriculum.universities WHERE code = %s", UNIVERSITY)[0][0]
        rows = q("""SELECT v.id, v.version_code FROM curriculum.program_versions v JOIN curriculum.programs p ON p.id = v.program_id
                    WHERE p.university_id = %s AND p.code = %s AND v.is_current AND v.archived_at IS NULL""", self.university, PROGRAM)
        if len(rows) != 1:
            sys.exit("Cần đúng một phiên bản hiện hành của CTĐT CS.")
        self.version, self.version_code = rows[0]
        self.decimals, self.gpa_decimals = q('SELECT "CourseScoreDecimals", "GpaDecimals" FROM curriculum.grading_policies WHERE "UniversityId" = %s', self.university)[0]
        self.bands = q('SELECT "Letter", "MinScore", "Point4", "IsPassing" FROM curriculum.grade_scales WHERE "UniversityId" = %s ORDER BY "MinScore" DESC', self.university)
        self.courses = {}
        for cid, name, code, credits, semester, order, revision, gpa, course_id in q(
                """SELECT id, course_name_snapshot, course_code_snapshot, credits, semester_source_value, display_order, grade_scheme_revision, counts_toward_gpa, course_id
                   FROM curriculum.program_courses WHERE program_version_id = %s AND archived_at IS NULL ORDER BY display_order, id""", self.version):
            digits = "".join(c for c in semester or "" if c.isdigit())
            self.courses[cid] = dict(id=cid, name=name, code=code, credits=credits, semester=int(digits) if digits else UNSCHEDULED_SEMESTER, revision=revision,
                                     gpa=gpa, course_id=course_id, clos=[], components=[])
        for cid, clo, code in q("""SELECT c.program_course_id, c.id, c.code FROM curriculum.clos c WHERE c.program_course_id = ANY(%s) AND c.dataset_status <> 'archived'
                                   ORDER BY c.program_course_id, c.code""", list(self.courses)):
            self.courses[cid]["clos"].append((clo, code))
        self.reload_components()

    def reload_components(self):
        for course in self.courses.values():
            course["components"] = []
        for cid, comp, code, name, kind, weight, maximum in self.conn.execute(
                """SELECT "ProgramCourseId", "Id", "Code", "Name", "Kind", "Weight", "MaxScore" FROM curriculum.assessment_components
                   WHERE "ProgramCourseId" = ANY(%s) ORDER BY "ProgramCourseId", "DisplayOrder", "Id" """, (list(self.courses),)).fetchall():
            self.courses[cid]["components"].append(dict(id=comp, code=code, name=name, kind=kind, weight=weight, max=maximum))

    def outcome(self, components, scores):
        """GradeRules.Total and GradeRules.Outcome."""
        total = rounded(sum(scores[c["id"]] / c["max"] * c["weight"] for c in components) / 10, self.decimals)
        letter, _, point, passed = next(b for b in self.bands if total >= b[1])
        return total, letter, point, passed


# --- schemes ----------------------------------------------------------------------------------------------------------

def load_schemes(ctx: Context, manifest: dict) -> None:
    """A scheme for every course that has none; links of existing schemes that do not sum to 100 % are evened out."""
    manifest["components"], manifest["cloWeights"], manifest["revisions"] = [], [], {}
    for course in ctx.courses.values():
        clos = [c for c, _ in course["clos"]]
        if not clos:
            sys.exit(f"Học phần {course['name']} chưa có CLO.")
        changed = False
        if not course["components"]:
            scheme, _ = course_kind(course["name"])
            for order, (code, name, kind, weight, which) in enumerate(SCHEMES[scheme], 1):
                component = ctx.conn.execute(
                    """INSERT INTO curriculum.assessment_components ("ProgramCourseId", "Code", "Name", "Kind", "Weight", "MaxScore", "DisplayOrder", school_id)
                       VALUES (%s, %s, %s, %s, %s, 10, %s, %s) RETURNING "Id" """, (course["id"], code, name, kind, weight, order, ctx.university)).fetchone()[0]
                targets = clos[:1] if which == "first" else clos[:math.ceil(len(clos) / 2)] if which == "half" else clos
                for clo, share in zip(targets, shares(len(targets))):
                    ctx.conn.execute('INSERT INTO curriculum.assessment_component_clos ("ComponentId", "CloId", "Weight", school_id) VALUES (%s, %s, %s, %s)',
                                     (component, clo, share, ctx.university))
                manifest["components"].append(component)
                changed = True
        else:
            for component in course["components"]:
                links = ctx.conn.execute('SELECT "CloId", "Weight" FROM curriculum.assessment_component_clos WHERE "ComponentId" = %s ORDER BY "CloId"',
                                         (component["id"],)).fetchall()
                if links and sum(w for _, w in links) != 100:
                    for (clo, weight), share in zip(links, shares(len(links))):
                        ctx.conn.execute('UPDATE curriculum.assessment_component_clos SET "Weight" = %s WHERE "ComponentId" = %s AND "CloId" = %s', (share, component["id"], clo))
                        manifest["cloWeights"].append([component["id"], clo, str(weight), str(share)])
                    changed = True
        if changed:
            manifest["revisions"][str(course["id"])] = course["revision"]
            ctx.conn.execute("UPDATE curriculum.program_courses SET grade_scheme_revision = grade_scheme_revision + 1 WHERE id = %s", (course["id"],))
    ctx.reload_components()


# --- people -----------------------------------------------------------------------------------------------------------

def person(rng: random.Random) -> str:
    if rng.random() < 0.8:
        return f"{rng.choice(FAMILY)} {rng.choice(MALE_MIDDLE)} {rng.choice(MALE)}"
    return f"{rng.choice(FAMILY)} {rng.choice(FEMALE_MIDDLE)} {rng.choice(FEMALE)}"


def build_people(ctx: Context, rng: random.Random, now: datetime) -> list[dict]:
    students = []
    for cohort, (intake, classes) in COHORTS.items():
        sequence = 0
        done = [s for s in range(1, 10) if calendar(period_of(intake, s))[1] <= now]
        members = []
        for number in range(1, classes + 1):
            for _ in range(rng.randint(*CLASS_SIZE)):
                sequence += 1
                members.append(dict(code=f"DEMO{cohort}{sequence:03d}", name=person(rng), cohort=cohort, klass=f"KHMT{number:02d}-K{cohort}", group=f"K{cohort}-{number:02d}",
                                    ability=max(-2.3, min(2.3, rng.gauss(0, 1))), status="studying", last=99, exempt=rng.random() < 0.03))
        # A few leave: the weaker, the likelier. Some are on leave now. Nobody leaves before a first published semester.
        if len(done) >= 2:
            leaving = sorted(members, key=lambda m: m["ability"] + rng.gauss(0, 0.8))[:round(len(members) * rng.uniform(0.04, 0.06))]
            for m in leaving:
                m["status"], m["last"] = "dropped", rng.choice(done[:-1])
            for m in rng.sample([m for m in members if m["status"] == "studying"], 2 if cohort != 67 else 1):
                m["status"], m["last"] = "suspended", done[-1]
        students += members
    return students


# --- study ------------------------------------------------------------------------------------------------------------

def component_scores(ctx, rng, course, student, mean, boost, weak):
    scores = {}
    for component in course["components"]:
        if component["kind"] == "attendance":
            raw, step = 8.3 + 0.7 * student["ability"] + rng.gauss(0, 0.8), 0.5
        elif component["kind"] == "final":
            raw, step = mean + boost - 0.35 + 1.15 * student["ability"] + rng.gauss(0, 0.9), 0.25
        else:
            raw, step = mean + boost + 0.15 + 0.95 * student["ability"] + rng.gauss(0, 0.8), 0.5
        if weak and component["kind"] != "attendance":
            raw = rng.uniform(1.0, 3.4) if component["kind"] == "final" else min(raw, rng.uniform(2.5, 5.0))
        scores[component["id"]] = min(Decimal(10), max(Decimal(0), Decimal(str(round(raw / step) * step)))) * component["max"] / 10
    return scores


def simulate(ctx: Context, rng: random.Random, students: list[dict], now: datetime):
    """Chronological: scheduled courses of each class, then retakes and improvements queued by earlier results."""
    by_semester = defaultdict(list)
    for course in ctx.courses.values():
        by_semester[course["semester"]].append(course)
    mean = {c["id"]: course_kind(c["name"])[1] + rng.gauss(0, 0.15) for c in ctx.courses.values()}
    plan = defaultdict(list)  # period → (cohort, semester)
    for cohort, (intake, _) in COHORTS.items():
        for semester in range(1, 10):
            period = period_of(intake, semester)
            if calendar(period)[0] <= now:
                plan[period].append((cohort, semester))
    order = lambda p: (int(p[:4]), {"1": 1, "2": 2, "HE": 3}[p[12:]])  # noqa: E731
    queue = defaultdict(list)  # period → (student, course)
    offerings, enrolments = {}, []
    klass_effect = defaultdict(lambda: rng.gauss(0, 0.2))

    def study(student, course, period, group, target):
        published = calendar(period)[1] <= now
        key = (course["id"], period, group)
        offerings.setdefault(key, dict(course=course["id"], period=period, group=group, target=target, published=published))
        earlier = student.setdefault("attempts", {}).setdefault(course["id"], [])
        attempt = "first" if not earlier else "improve" if any(a["passed"] for a in earlier) else "retake"
        row = dict(student=student, offering=key, attempt=attempt, special=None, scores={}, total=None, letter=None, point=None, passed=None, published=published)
        if published and student["exempt"] and course["name"].startswith("Tiếng Anh"):
            row.update(special="R", letter="R", passed=True)
        elif published:
            chance = 0.025 + 0.16 / (1 + math.exp(1.8 * (student["ability"] + 0.9)))
            weak = rng.random() < (chance if attempt == "first" else chance / 3) and course_kind(course["name"])[0] in ("theory", "coding")
            boost = klass_effect[(student["klass"], course["id"])] + (0.35 if attempt != "first" else 0)
            scores = component_scores(ctx, rng, course, student, mean[course["id"]], boost, weak)
            total, letter, point, passed = ctx.outcome(course["components"], scores)
            row.update(scores=scores, total=total, letter=letter, point=point, passed=passed)
        enrolments.append(row)
        student.setdefault("taken", set()).add((course["id"], period))
        if published:
            earlier.append(dict(period=period, passed=row["passed"], point=row["point"]))
            again = not row["passed"] and sum(not a["passed"] for a in earlier) <= 3
            better = row["letter"] == "D" and attempt == "first" and rng.random() < 0.08
            if again or better:
                queue[next_period(period)].append((student, course))

    periods = sorted(plan, key=order)
    current = periods[0]
    while True:
        if calendar(current)[0] > now:
            break
        for cohort, semester in plan.get(current, []):
            for student in (s for s in students if s["cohort"] == cohort and s["last"] >= semester):
                for course in by_semester[semester]:
                    study(student, course, current, student["group"], student["klass"])
        waiting = defaultdict(list)
        for student, course in queue.pop(current, []):
            if (course["id"], current) in student.setdefault("taken", set()) or not active(student, current):
                continue
            waiting[course["id"]].append(student)
        for course_id, people in waiting.items():
            for i, student in enumerate(people):
                study(student, ctx.courses[course_id], current, f"HL{i // 50 + 1:02d}", None)
        current = next_period(current)
    for student in students:
        finish(ctx, student)
    return offerings, enrolments


def active(student, period):
    """A student on leave or gone takes no retake after the last semester studied."""
    if student["last"] == 99:
        return True
    intake = COHORTS[student["cohort"]][0]
    return calendar(period)[0] <= calendar(period_of(intake, student["last"]))[1]


def transcript(ctx, student):
    """(cumulative GPA, GPA credits, earned credits): GpaRules.Cumulative with the "highest" retake policy."""
    points = credits = earned = 0
    for course_id, attempts in student.get("attempts", {}).items():
        if not attempts:  # still being studied
            continue
        course = ctx.courses[course_id]
        best = max(attempts, key=lambda a: (a["point"] if a["point"] is not None else (Decimal(0) if a["passed"] else Decimal(-1)), a["passed"]))
        if best["passed"]:
            earned += course["credits"]
        if course["gpa"] and best["point"] is not None:
            points += best["point"] * course["credits"]
            credits += course["credits"]
    return (rounded(Decimal(points) / credits, ctx.gpa_decimals) if credits else None), credits, earned


def finish(ctx, student):
    student["gpa"], _, student["earned"] = transcript(ctx, student)
    passed_all = all(any(a["passed"] for a in student.get("attempts", {}).get(c, [])) for c in ctx.courses)
    if student["status"] == "studying" and passed_all and student["gpa"] >= 2:
        student["status"] = "graduated"


# --- database ---------------------------------------------------------------------------------------------------------

def copy(conn, table, columns, rows):
    quoted = ", ".join(f'"{c}"' if c[0].isupper() else c for c in columns)
    with conn.cursor() as cur, cur.copy(f"COPY curriculum.{table} ({quoted}) FROM STDIN") as out:
        for row in rows:
            out.write_row(row)


def load(conn, args):
    now = datetime.now(timezone.utc)
    rng = random.Random(SEED)
    ctx = Context(conn)
    codes = [f"KHMT{n:02d}-K{c}" for c, (_, classes) in COHORTS.items() for n in range(1, classes + 1)]
    clash = conn.execute('SELECT count(*) FROM curriculum.home_classes WHERE "ProgramVersionId" = %s AND "Code" = ANY(%s)', (ctx.version, codes)).fetchone()[0]
    clash += conn.execute("""SELECT count(*) FROM curriculum.academic_students WHERE "UniversityId" = %s AND "StudentCode" ~ '^DEMO(67|68|69|70|71)[0-9]{3}$'""",
                          (ctx.university,)).fetchone()[0]
    if clash:
        sys.exit("Dữ liệu K67–K71 (hoặc lớp trùng mã) đã có. Không nạp lần hai; dùng lệnh remove trước nếu muốn sinh lại.")
    manifest = {"note": NOTE, "seed": SEED, "generatedAt": now.isoformat(), "university": ctx.university, "version": ctx.version}
    load_schemes(ctx, manifest)
    students = build_people(ctx, rng, now)
    offerings, enrolments = simulate(ctx, rng, students, now)

    classes = {}
    for cohort, (intake, count) in COHORTS.items():
        for n in range(1, count + 1):
            code = f"KHMT{n:02d}-K{cohort}"
            classes[code] = conn.execute(
                """INSERT INTO curriculum.home_classes ("ProgramVersionId", "CohortCode", "Code", "Name", "CreatedAt", school_id)
                   VALUES (%s, %s, %s, %s, %s, %s) RETURNING "Id" """,
                (ctx.version, f"K{cohort}", code, f"Khoa học máy tính {n:02d} – K{cohort} (dữ liệu giả lập)", datetime(intake, 8, 25, tzinfo=timezone.utc), ctx.university)).fetchone()[0]
    copy(conn, "academic_students", ["UniversityId", "StudentCode", "FullName", "CreatedAt", "HomeClassId", "ProgramVersionId", "CohortCode", "Status", "school_id"],
         ((ctx.university, s["code"], s["name"], datetime(COHORTS[s["cohort"]][0], 8, 25, tzinfo=timezone.utc), classes[s["klass"]], ctx.version, f"K{s['cohort']}", s["status"],
           ctx.university) for s in students))
    student_ids = dict(conn.execute('SELECT "StudentCode", "Id" FROM curriculum.academic_students WHERE "HomeClassId" = ANY(%s)', (list(classes.values()),)).fetchall())

    def offering_row(o):
        opened, published = calendar(o["period"])
        return (ctx.version, o["course"], o["period"], opened, classes.get(o["target"]), o["group"], 60, "published" if o["published"] else "draft",
                published if o["published"] else None, published if o["published"] else None, ctx.university)
    copy(conn, "course_offerings", ["ProgramVersionId", "ProgramCourseId", "AcademicPeriod", "CreatedAt", "TargetHomeClassId", "GroupName", "Capacity", "GradeStatus",
                                    "SubmittedAt", "PublishedAt", "school_id"], (offering_row(o) for o in offerings.values()))
    groups = sorted({k[2] for k in offerings})
    offering_ids = {(c, p, g): i for i, c, p, g in conn.execute(
        'SELECT "Id", "ProgramCourseId", "AcademicPeriod", "GroupName" FROM curriculum.course_offerings WHERE "ProgramVersionId" = %s AND "GroupName" = ANY(%s)',
        (ctx.version, groups)).fetchall()}
    offering_ids = {k: offering_ids[k] for k in offerings}

    copy(conn, "course_enrollments", ["ProgramCourseId", "StudentId", "AcademicPeriod", "Revision", "CreatedAt", "OfferingId", "AttemptKind", "SpecialMark", "FinalScore",
                                      "LetterGrade", "GradePoint", "Passed", "PublishedAt", "school_id"],
         ((e["offering"][0], student_ids[e["student"]["code"]], e["offering"][1], 1, calendar(e["offering"][1])[0], offering_ids[e["offering"]], e["attempt"], e["special"],
           e["total"], e["letter"], e["point"], e["passed"], calendar(e["offering"][1])[1] if e["published"] else None, ctx.university) for e in enrolments))
    enrolment_ids = {(o, s): i for i, o, s in conn.execute('SELECT "Id", "OfferingId", "StudentId" FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s)',
                                                           (list(offering_ids.values()),)).fetchall()}

    def grades():
        for e in enrolments:
            entered = calendar(e["offering"][1])[1].replace(hour=1)
            for component, score in e["scores"].items():
                yield enrolment_ids[offering_ids[e["offering"]], student_ids[e["student"]["code"]]], component, score, entered
    # Actor 0 is the system, as in the packaged demo: no person entered these grades.
    copy(conn, "student_grades", ["EnrollmentId", "ComponentId", "Score", "UpdatedAt", "UpdatedBy", "school_id"], ((e, c, s, t, 0, ctx.university) for e, c, s, t in grades()))
    copy(conn, "grade_changes", ["EnrollmentId", "ComponentId", "NewScore", "ActorId", "ChangedAt", "Source", "Reason", "school_id"],
         ((e, c, s, 0, t, "import", NOTE, ctx.university) for e, c, s, t in grades()))
    manifest.update(classes=sorted(classes.values()), students=sorted(student_ids.values()), offerings=sorted(offering_ids.values()))
    os.makedirs(os.path.dirname(os.path.abspath(args.manifest)), exist_ok=True)
    with open(args.manifest, "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False)
    print(f"{len(classes)} lớp, {len(students)} sinh viên, {len(offerings)} lớp học phần, {len(enrolments)} lượt học, "
          f"{sum(len(e['scores']) for e in enrolments)} điểm thành phần; {len(manifest['components'])} đầu điểm mới, {len(manifest['cloWeights'])} tỷ trọng CLO được chỉnh về 100%.")


def read_manifest(args):
    with open(args.manifest, encoding="utf-8") as f:
        return json.load(f)


def check(conn, args):
    m, ctx, problems = read_manifest(args), Context(conn), []
    for course in ctx.courses.values():
        if sum(c["weight"] for c in course["components"]) != 100:
            problems.append(f"{course['name']}: tổng trọng số khác 100%")
        links = conn.execute('SELECT "ComponentId", "CloId", "Weight" FROM curriculum.assessment_component_clos WHERE "ComponentId" = ANY(%s)',
                             ([c["id"] for c in course["components"]],)).fetchall()
        for component in course["components"]:
            if sum(w for c, _, w in links if c == component["id"]) != 100:
                problems.append(f"{course['name']}/{component['code']}: tỷ trọng CLO khác 100%")
        if {clo for clo, _ in course["clos"]} - {clo for _, clo, _ in links}:
            problems.append(f"{course['name']}: có CLO chưa được đánh giá")
    rows = conn.execute('SELECT "Id", "ProgramCourseId", "FinalScore", "LetterGrade", "GradePoint", "Passed", "SpecialMark", "PublishedAt" FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s)',
                        (m["offerings"],)).fetchall()
    scores = defaultdict(dict)
    for e, c, s in conn.execute('SELECT g."EnrollmentId", g."ComponentId", g."Score" FROM curriculum.student_grades g JOIN curriculum.course_enrollments e ON e."Id" = g."EnrollmentId" WHERE e."OfferingId" = ANY(%s)',
                                (m["offerings"],)).fetchall():
        scores[e][c] = s
    for e, course, total, letter, point, passed, special, published in rows:
        if published and special is None and ctx.outcome(ctx.courses[course]["components"], scores[e]) != (total, letter, point, passed):
            problems.append(f"Lượt học {e}: điểm tổng kết không khớp quy tắc")
        if not published and (total is not None or scores[e]):
            problems.append(f"Lượt học {e}: chưa công bố mà đã có điểm")
    duplicates = conn.execute('SELECT count(*) FROM (SELECT 1 FROM curriculum.course_enrollments WHERE "StudentId" = ANY(%s) GROUP BY "StudentId", "ProgramCourseId", "AcademicPeriod" HAVING count(*) > 1) d',
                              (m["students"],)).fetchone()[0]
    if duplicates:
        problems.append(f"{duplicates} sinh viên học trùng học phần trong một kỳ")
    for table in ("home_classes", "academic_students", "course_offerings", "course_enrollments", "student_grades", "grade_changes", "assessment_components", "assessment_component_clos"):
        n = conn.execute(f"SELECT count(*) FROM curriculum.{table} WHERE school_id IS DISTINCT FROM %s", (ctx.university,)).fetchone()[0]
        if n:
            problems.append(f"{table}: {n} dòng sai trường")
    print(f"{len(rows)} lượt học được tính lại; " + ("không có lỗi." if not problems else f"{len(problems)} lỗi:"))
    for p in problems[:20]:
        print(" -", p)
    sizes = conn.execute('SELECT "CohortCode", count(DISTINCT "HomeClassId"), count(*) FROM curriculum.academic_students WHERE "Id" = ANY(%s) GROUP BY 1 ORDER BY 1', (m["students"],)).fetchall()
    status = conn.execute('SELECT "CohortCode", "Status", count(*) FROM curriculum.academic_students WHERE "Id" = ANY(%s) GROUP BY 1, 2 ORDER BY 1, 2', (m["students"],)).fetchall()
    for cohort, classes, n in sizes:
        print(f"  {cohort}: {classes} lớp, {n} sinh viên; " + ", ".join(f"{s} {k}" for c, s, k in status if c == cohort))
    letters = Counter(dict(conn.execute('SELECT coalesce("LetterGrade", \'(chưa công bố)\'), count(*) FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s) GROUP BY 1', (m["offerings"],)).fetchall()))
    graded = sum(v for k, v in letters.items() if k in "ABCDF")
    print("  Phân bố điểm chữ: " + ", ".join(f"{k} {letters[k]} ({letters[k] * 100 / graded:.1f}%)" for k in "ABCDF") + f"; miễn học {letters['R']}; chưa công bố {letters['(chưa công bố)']}")
    if problems:
        sys.exit(1)


def remove(conn, args):
    m = read_manifest(args)
    enrolments = 'SELECT "Id" FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s)'
    for sql, ids in (
            (f'DELETE FROM curriculum.grade_changes WHERE "EnrollmentId" IN ({enrolments})', m["offerings"]),
            (f'DELETE FROM curriculum.student_grades WHERE "EnrollmentId" IN ({enrolments})', m["offerings"]),
            ('DELETE FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s)', m["offerings"]),
            ('DELETE FROM curriculum.offering_lecturers WHERE "OfferingId" = ANY(%s)', m["offerings"]),
            ('DELETE FROM curriculum.course_offerings WHERE "Id" = ANY(%s)', m["offerings"]),
            ('DELETE FROM curriculum.academic_students WHERE "Id" = ANY(%s)', m["students"]),
            ('DELETE FROM curriculum.home_classes WHERE "Id" = ANY(%s)', m["classes"]),
            ('DELETE FROM curriculum.assessment_component_clos WHERE "ComponentId" = ANY(%s)', m["components"]),
            ('DELETE FROM curriculum.assessment_components WHERE "Id" = ANY(%s)', m["components"])):
        print(f"  {conn.execute(sql, (ids,)).rowcount:>6} dòng: {sql.split('curriculum.')[1].split(' ')[0]}")
    for component, clo, before, after in m["cloWeights"]:
        # Only where the value is still the one this tool wrote: a later edit by a person is kept.
        conn.execute('UPDATE curriculum.assessment_component_clos SET "Weight" = %s WHERE "ComponentId" = %s AND "CloId" = %s AND "Weight" = %s', (before, component, clo, after))
    for course, revision in m["revisions"].items():
        conn.execute("UPDATE curriculum.program_courses SET grade_scheme_revision = %s WHERE id = %s AND grade_scheme_revision = %s", (revision, int(course), revision + 1))
    print("Đã gỡ dữ liệu giả lập K67–K71.")


def export(conn, args):
    from openpyxl import Workbook
    from openpyxl.styles import Font
    m, ctx = read_manifest(args), Context(conn)
    book = Workbook()

    def sheet(title, header, rows, widths):
        page = book.create_sheet(title)
        page.append(header)
        for cell in page[1]:
            cell.font = Font(bold=True)
        for row in rows:
            page.append([float(v) if isinstance(v, Decimal) else v for v in row])
        page.freeze_panes = "A2"
        page.auto_filter.ref = page.dimensions
        for i, width in enumerate(widths):
            page.column_dimensions[chr(65 + i)].width = width
    first = book.active
    first.title = "Đọc trước"
    for line in ("DỮ LIỆU GIẢ LẬP – không phải sinh viên, lớp hay điểm thật.", "Chương trình: Khoa học máy tính (CS), trường TRUONG-01, phiên bản CTĐT " + ctx.version_code,
                 "Khóa K67–K71; K67 nhập học 2022 … K71 nhập học 2026 (giả định). K67 học 9 kỳ trong 4 năm, kỳ 7 học trong hè.",
                 "Mã sinh viên bắt đầu bằng DEMO. Sinh bởi tools/demo-data/cs_academics.py, seed " + str(m["seed"]), "Không dùng làm minh chứng trong hồ sơ kiểm định nộp thật."):
        first.append([line])
    first.column_dimensions["A"].width = 110
    sheet("Lớp", ["Mã lớp", "Tên lớp", "Khóa", "Sĩ số"], conn.execute(
        'SELECT h."Code", h."Name", h."CohortCode", (SELECT count(*) FROM curriculum.academic_students s WHERE s."HomeClassId" = h."Id") FROM curriculum.home_classes h WHERE h."Id" = ANY(%s) ORDER BY 3, 1',
        (m["classes"],)).fetchall(), [16, 52, 8, 8])
    attempts = defaultdict(lambda: defaultdict(list))
    for s, course, point, passed in conn.execute('SELECT "StudentId", "ProgramCourseId", "GradePoint", "Passed" FROM curriculum.course_enrollments WHERE "OfferingId" = ANY(%s) AND "PublishedAt" IS NOT NULL',
                                                 (m["offerings"],)).fetchall():
        attempts[s][course].append(dict(point=point, passed=passed))
    people = []
    for i, code, name, klass, cohort, status in conn.execute(
            'SELECT s."Id", s."StudentCode", s."FullName", h."Code", s."CohortCode", s."Status" FROM curriculum.academic_students s JOIN curriculum.home_classes h ON h."Id" = s."HomeClassId" WHERE s."Id" = ANY(%s) ORDER BY 2',
            (m["students"],)).fetchall():
        gpa, _, earned = transcript(ctx, {"attempts": attempts[i]})
        people.append((code, name, klass, cohort, {"studying": "Đang học", "graduated": "Tốt nghiệp", "dropped": "Thôi học", "suspended": "Bảo lưu"}[status], earned, gpa))
    sheet("Sinh viên", ["Mã SV", "Họ tên", "Lớp", "Khóa", "Trạng thái", "Tín chỉ tích lũy", "GPA tích lũy"], people, [13, 26, 14, 8, 12, 16, 13])
    clo_codes = {clo: code for c in ctx.courses.values() for clo, code in c["clos"]}
    links = defaultdict(list)
    for component, clo, weight in conn.execute('SELECT "ComponentId", "CloId", "Weight" FROM curriculum.assessment_component_clos ORDER BY 1, 2').fetchall():
        links[component].append(f"{clo_codes.get(clo, clo)} {weight:g}%")
    sheet("Cơ cấu điểm", ["Học kỳ", "Mã HP", "Học phần", "Tín chỉ", "Đầu điểm", "Tên đầu điểm", "Loại", "Trọng số %", "Đánh giá CLO"],
          [(c["semester"], c["code"], c["name"], c["credits"], k["code"], k["name"], k["kind"], k["weight"], ", ".join(links[k["id"]])) for c in ctx.courses.values() for k in c["components"]],
          [8, 10, 44, 8, 10, 34, 12, 11, 50])
    sheet("Lớp học phần", ["Học kỳ", "Mã LHP", "Nhóm", "Học phần", "Lớp", "Sĩ số", "Trạng thái điểm"], conn.execute(
        """SELECT o."AcademicPeriod", o."Code", o."GroupName", c.course_name_snapshot, h."Code", (SELECT count(*) FROM curriculum.course_enrollments e WHERE e."OfferingId" = o."Id"),
                  CASE o."GradeStatus" WHEN 'published' THEN 'Đã công bố' ELSE 'Đang học' END
           FROM curriculum.course_offerings o JOIN curriculum.program_courses c ON c.id = o."ProgramCourseId" LEFT JOIN curriculum.home_classes h ON h."Id" = o."TargetHomeClassId"
           WHERE o."Id" = ANY(%s) ORDER BY 1, 4, 3""", (m["offerings"],)).fetchall(), [16, 9, 9, 44, 14, 8, 15])
    sheet("Bảng điểm", ["Mã SV", "Họ tên", "Khóa", "Học kỳ", "Học phần", "Lần học", "Điểm tổng kết", "Điểm chữ", "Điểm hệ 4", "Kết quả"], conn.execute(
        """SELECT s."StudentCode", s."FullName", s."CohortCode", e."AcademicPeriod", c.course_name_snapshot, CASE e."AttemptKind" WHEN 'first' THEN 'Lần đầu' WHEN 'retake' THEN 'Học lại' ELSE 'Cải thiện' END,
                  e."FinalScore", e."LetterGrade", e."GradePoint", CASE WHEN e."Passed" THEN 'Đạt' WHEN e."Passed" = false THEN 'Không đạt' ELSE 'Đang học' END
           FROM curriculum.course_enrollments e JOIN curriculum.academic_students s ON s."Id" = e."StudentId" JOIN curriculum.program_courses c ON c.id = e."ProgramCourseId"
           WHERE e."OfferingId" = ANY(%s) ORDER BY 1, 4, 5""", (m["offerings"],)).fetchall(), [13, 26, 8, 16, 44, 11, 14, 10, 10, 11])
    book.save(args.out)
    print(f"Đã xuất {args.out}")


def main():
    parser = argparse.ArgumentParser(description="Dữ liệu học vụ GIẢ LẬP của ngành CS, TRUONG-01")
    parser.add_argument("command", choices=["load", "check", "export", "remove"])
    parser.add_argument("--dsn", default=os.environ.get("DEMO_DSN"))
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--out", default="cs-k67-k71.xlsx")
    args = parser.parse_args()
    if not args.dsn:
        sys.exit("Thiếu --dsn hoặc DEMO_DSN.")
    with psycopg.connect(args.dsn) as conn:  # one transaction: committed only when the whole command succeeds
        {"load": load, "check": check, "export": export, "remove": remove}[args.command](conn, args)


if __name__ == "__main__":
    main()
