import csv
from pathlib import Path

from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.neural_network import MLPClassifier
from sklearn.pipeline import FeatureUnion, Pipeline

ROOT = Path(__file__).resolve().parent
LABELS = ("skills", "requirements", "responsibilities", "conditions", "other")


def load_data(name):
    with (ROOT / (name + ".csv")).open(encoding="utf-8-sig", newline="") as source_file:
        rows = list(csv.DictReader(source_file))
    return [row["text"] for row in rows], [row["label"] for row in rows]


def make_model():
    return Pipeline(
        [
            (
                "features",
                FeatureUnion(
                    [
                        (
                            "words",
                            TfidfVectorizer(
                                ngram_range=(1, 2), token_pattern=r"(?u)\b[\w+#.-]+", min_df=2
                            ),
                        ),
                        (
                            "chars",
                            TfidfVectorizer(
                                analyzer="char_wb", ngram_range=(3, 5), min_df=2, max_features=6000
                            ),
                        ),
                    ]
                ),
            ),
            (
                "network",
                MLPClassifier(
                    hidden_layer_sizes=(48,),
                    max_iter=150,
                    random_state=42,
                    batch_size=64,
                    learning_rate_init=0.003,
                ),
            ),
        ]
    )


def make_lite_model():
    from sklearn.linear_model import LogisticRegression

    return Pipeline(
        [
            (
                "words",
                TfidfVectorizer(
                    ngram_range=(1, 1), token_pattern=r"(?u)\b[\w+#.-]+", max_features=2500
                ),
            ),
            ("classifier", LogisticRegression(max_iter=500, C=2.0, random_state=42)),
        ]
    )
