"""Exit 0 only for the supported Python ML runtime."""

import sys

try:
    import sklearn

    sys.exit(0 if sklearn.__version__ == "1.8.0" else 1)
except Exception:
    sys.exit(1)
