# -*- coding: utf-8 -*-
"""Run pip from the bundled copy using the app's embedded Python (no system Python needed)."""
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools", "pip_bundle"))

from pip._internal.cli.main import main

if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))