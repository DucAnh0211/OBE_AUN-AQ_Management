class SarError(Exception):
    """A controlled message for the .NET caller; never includes provider response bodies or document text."""


class TruncatedError(SarError):
    """The model stopped at the token limit, often in a repetition loop; a smaller input usually succeeds."""
