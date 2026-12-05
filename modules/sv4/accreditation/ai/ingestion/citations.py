"""Evidence codes a SAR cites, e.g. "[H1.01.01.01]" (Vietnamese self-assessment convention) or "[MC-2.3/05]"."""
import re

# H-codes may appear without brackets; any other code must be bracketed so plain numbers are never taken as codes.
_H_CODE = re.compile(r"(?<![\w.])H\d{1,2}(?:\.\d{1,3}){2,4}(?![\w])", re.IGNORECASE)
_BRACKETED = re.compile(r"\[\s*([A-Za-z]{1,6}[-_]?\d[\w.\-/]{0,40}?)\s*\]")


def codes(text: str) -> list[str]:
    """Distinct codes in order of appearance, upper-cased, matching the .NET evidence code rule."""
    found: list[tuple[int, str]] = [(m.start(), m.group(0)) for m in _H_CODE.finditer(text)]
    found += [(m.start(1), m.group(1)) for m in _BRACKETED.finditer(text)]
    result: list[str] = []
    for _, code in sorted(found):
        code = code.strip().strip(".-_/").upper()
        if 1 < len(code) <= 60 and code not in result:
            result.append(code)
    return result
