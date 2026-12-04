import json

import joblib
from model import ROOT, load_data, make_lite_model, make_model
from sklearn.metrics import accuracy_score, classification_report, f1_score

train_texts, train_labels = load_data("train")
test_texts, test_labels = load_data("test")
metrics = {"train_rows": len(train_texts), "test_rows": len(test_texts), "models": {}}
for name, factory in [("lite", make_lite_model), ("full", make_model)]:
    model = factory().fit(train_texts, train_labels)
    predicted = model.predict(test_texts)
    metrics["models"][name] = {
        "accuracy": accuracy_score(test_labels, predicted),
        "macro_f1": f1_score(test_labels, predicted, average="macro"),
    }
    print(name, classification_report(test_labels, predicted, zero_division=0), flush=True)
    joblib.dump(model, ROOT / ("vacancy_" + name + ".joblib"), compress=3)
(ROOT / "metrics.json").write_text(json.dumps(metrics, indent=2), encoding="utf-8")
