import csv
import re
from pathlib import Path
from sklearn.pipeline import Pipeline, FeatureUnion
from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.neural_network import MLPClassifier

ROOT = Path(__file__).resolve().parent
LABELS = ("skills", "requirements", "responsibilities", "conditions", "other")
HEADINGS = {"навыки": "skills", "ключевые навыки": "skills", "требования": "requirements", "обязанности": "responsibilities", "условия": "conditions", "мы предлагаем": "conditions", "о компании": "other"}

def load_data(name):
    with (ROOT / (name + ".csv")).open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    return [r["text"] for r in rows], [r["label"] for r in rows]

def make_model():
    return Pipeline([
        ("features", FeatureUnion([
            ("words", TfidfVectorizer(ngram_range=(1, 2), token_pattern=r"(?u)\b[\w+#.-]+", min_df=2)),
            ("chars", TfidfVectorizer(analyzer="char_wb", ngram_range=(3, 5), min_df=2, max_features=6000))
        ])),
        ("network", MLPClassifier(hidden_layer_sizes=(48,), max_iter=150, random_state=42, batch_size=64, learning_rate_init=0.003))
    ])

def analyze(model, description, skills):
    result = {label: [] for label in LABELS}
    result["skills"] = list(dict.fromkeys(s.strip() for s in skills if isinstance(s, str) and s.strip()))
    fragments = []
    section = None
    for raw in description.splitlines():
        line = raw.strip().lstrip("•–—- ").strip()
        if not line:
            continue
        first, sep, rest = line.partition(":")
        if first.strip().lower() in HEADINGS and (sep or first == line):
            section = HEADINGS[first.strip().lower()]
            line = rest.strip()
        if line:
            fragments.append((line, section))
    if fragments:
        texts = [line for line, _ in fragments]
        probabilities = model.predict_proba(texts)
        for (line, section), probs in zip(fragments, probabilities):
            idx = probs.argmax()
            # Uncertain classifications go to other; headings supply explicit context.
            label = section or (str(model.classes_[idx]) if probs[idx] >= 0.65 else "other")
            if line not in result[label]:
                result[label].append(line)
    return result

# Compact word-level classifier, separate from the word/character MLP.
def make_lite_model():
    from sklearn.linear_model import LogisticRegression
    return Pipeline([('words', TfidfVectorizer(ngram_range=(1,1),token_pattern=r'(?u)\b[\w+#.-]+',max_features=2500)),('classifier',LogisticRegression(max_iter=500,C=2.0,random_state=42))])
