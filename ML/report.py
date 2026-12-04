"""Краткий экстрактивный отчёт: модель + явные заголовки + фильтр повторов."""

import re

from model import LABELS

HEADINGS = {
    "skills": ("навыки", "ключевые навыки", "стек", "технологии", "tech stack"),
    "requirements": (
        "требования",
        "наши требования",
        "обязательные требования",
        "что важно",
        "ожидания",
        "что мы ожидаем",
        "что нужно",
        "мы ожидаем",
        "что нужно знать",
        "наш кандидат",
        "требования к кандидату",
        "requirements",
        "must have",
    ),
    "preferred": (
        "будет плюсом",
        "будет преимуществом",
        "желательно",
        "желательные требования",
        "преимуществом будет",
        "nice to have",
        "nice-to-have",
    ),
    "responsibilities": (
        "обязанности",
        "основные обязанности",
        "задачи",
        "чем предстоит заниматься",
        "что предстоит делать",
        "что нужно делать",
        "чем вы будете заниматься",
        "responsibilities",
    ),
    "conditions": (
        "условия",
        "условия работы",
        "мы предлагаем",
        "что мы предлагаем",
        "что предлагаем",
        "benefits",
        "conditions",
    ),
    "other": ("о компании", "о нас", "о проекте", "о команде", "как откликнуться", "about us"),
}
HEAD = {heading_text: key for key, headings in HEADINGS.items() for heading_text in headings}
PREFERRED = re.compile(
    r"^(?:будет (?:плюсом|преимуществом)|(?:желательно|приветствуется)|преимуществом будет|nice[- ]to[- ]have)(?:\b|:)",
    re.I,
)
EXPERIENCE = re.compile(r"\b(?:опыт\w*|стаж\w*|лет|года|год|месяц\w*|experience)\b", re.I)
CONCRETE = re.compile(
    r"\d|\b(?:sql|git|python|java|api|linux|docker|excel|erp|crm|1с|оформление|график|удал[её]н\w*|гибрид\w*|оклад|зарплат\w*|дмс|тк рф|смен\w*)\b|c#|c\+\+",
    re.I,
)
# Фильтруем только явно общие фразы, а не любые предложения о компании.
WATER = re.compile(
    r"^(?:мы (?:динамично развивающаяся|молодая и амбициозная) компания|дружный коллектив|молодой дружный коллектив|интересные задачи|уникальная возможность|жд[её]м (?:вашего отклика|вас в нашей команде)|присоединяйтесь к нашей команде|мы жд[её]м именно тебя|отличная возможность для роста)[.!\s]*$",
    re.I,
)


def norm(text):
    return re.sub(r"\s+", " ", text.casefold().replace("ё", "е")).strip(" .;:!?–—-")


def heading(line):
    first, sep, rest = line.partition(":")
    key = HEAD.get(norm(first))
    return (key, rest.strip() if sep else "") if key else (None, line)


def build_report(model, description, skills):
    result = {label: [] for label in (*LABELS, "preferred")}
    seen = {label: set() for label in result}
    for skill in skills:
        if isinstance(skill, str) and skill.strip() and norm(skill) not in seen["skills"]:
            result["skills"].append(skill.strip())
            seen["skills"].add(norm(skill))
    fragments = []
    section = None
    for raw in description.splitlines():
        line = raw.strip().lstrip("•–—-▪● ").strip()
        if not line:
            continue
        key, line = heading(line)
        if key:
            section = key
        if not line:
            continue
        # Split only explicit bullet separators; retain exact source substrings.
        for part in re.split(r"[•▪●]", line):
            part = part.strip()
            if part and not WATER.fullmatch(part):
                fragments.append((part, section))
    if fragments:
        probabilities = model.predict_proba([line for line, _ in fragments])
        for (line, section), probability in zip(fragments, probabilities):
            key = norm(line)
            if not key:
                continue
            class_index = probability.argmax()
            predicted = (
                str(model.classes_[class_index]) if probability[class_index] >= 0.65 else "other"
            )
            label = "preferred" if PREFERRED.match(line) else section or predicted
            if label not in result:
                label = "other"
            if key not in seen[label]:
                result[label].append(line)
                seen[label].add(key)
    # Важные конкретные сведения раньше общих. Никакие оставшиеся факты не отбрасываем.
    for label in ("requirements", "preferred", "responsibilities", "conditions"):
        result[label].sort(
            key=lambda line: (
                bool(EXPERIENCE.search(line)) if label == "requirements" else False,
                bool(CONCRETE.search(line)),
            ),
            reverse=True,
        )
    return result


NO_EXPERIENCE = re.compile(
    r"\b(?:без опыта(?: работы)?|опыт(?: работы)? не (?:требуется|обязателен|нужен)|не требуется опыт(?: работы)?)\b",
    re.I,
)
EXPERIENCE_RANGE = re.compile(
    r"\b(?:опыт(?: работы)?\s*(?:от|не менее|более)?\s*\d+\s*(?:[-–—]\s*\d+\s*)?(?:год(?:а|ов)?|лет|месяц(?:а|ев)?))\b",
    re.I,
)
SALARY = re.compile(
    r"(?<!\d)(?:(?:от|до)\s+)?\d[\d \u00a0]*(?:[–—-]\s*\d[\d \u00a0]*)?\s*(?:₽|руб(?:лей|ля|\.)?|RUB)(?!\w)",
    re.I,
)
PAY_CONTEXT = re.compile(r"зарплат|заработн\w* плат|оклад|оплат\w* труда|доход|ставка", re.I)
SKILLS_PATTERN = re.compile(
    r"(?<![\w])(?:C\#|C\+\+|\.NET|ASP\.NET Core|Python|JavaScript|TypeScript|Java|SQL|MySQL|PostgreSQL|Excel|Git|Docker|Linux|1С|CRM|ERP|REST API)(?![\w])",
    re.I,
)


def experience_evidence(description):
    matches = []
    for line in description.splitlines():
        for match in NO_EXPERIENCE.finditer(line):
            prefix = line[: match.start()]
            suffix = line[match.end() :]
            if re.search(
                r"\bне\s+$|не\s+(?:рассматриваем|бер[её]м|принимаем)[^.!?]*$", prefix, re.I
            ) or re.match(r"\s+(?:не\s+(?:рассматрива|принима|бер)|нельзя)", suffix, re.I):
                continue
            matches.append(match.group())
        matches.extend(match.group() for match in EXPERIENCE_RANGE.finditer(line))
    return list(dict.fromkeys(matches))


def full_report(model, description, skills):
    result = build_report(model, description, skills)
    result["experience_evidence"] = experience_evidence(description)
    result["salary_evidence"] = list(
        dict.fromkeys(
            match.group().strip()
            for line in description.splitlines()
            if PAY_CONTEXT.search(line) and not re.search(r"бонус|преми|штраф", line, re.I)
            for match in SALARY.finditer(line)
        )
    )
    known = {norm(skill) for skill in result["skills"]}
    for match in SKILLS_PATTERN.finditer(description):
        text = match.group()
        if norm(text) not in known:
            result["skills"].append(text)
            known.add(norm(text))
    return result


def lite_report(model, description, skills):
    result = build_report(model, description, skills)
    for key in ("requirements", "responsibilities", "conditions", "preferred", "other"):
        result[key] = result[key][:5]
    result["skills"] = result["skills"][:20]
    result["experience_evidence"] = experience_evidence(description)
    return result
