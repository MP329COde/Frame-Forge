import json
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen


ROOT = Path(__file__).resolve().parents[1]
TIMEOUT_SECONDS = 12


def catalog_urls():
    catalog_path = ROOT / "catalog" / "frameworks.json"
    with catalog_path.open(encoding="utf-8") as catalog_file:
        frameworks = json.load(catalog_file)

    urls = set()
    for framework in frameworks:
        url = framework.get("documentationUrl")
        if not isinstance(url, str) or not url.startswith(("https://", "http://")):
            raise ValueError(f"URL documentaire invalide pour {framework.get('id', '<id absent>')}")
        urls.add(url)
    return sorted(urls)


def check_url(url):
    headers = {"User-Agent": "FrameForge-catalog-link-check/1.0"}
    request = Request(url, headers=headers, method="HEAD")
    try:
        with urlopen(request, timeout=TIMEOUT_SECONDS) as response:
            return None if 200 <= response.status < 400 else f"{url}: HTTP {response.status}"
    except HTTPError as error:
        if error.code not in {403, 405, 501}:
            return f"{url}: HTTP {error.code}"
    except URLError as error:
        return f"{url}: {error.reason}"

    request = Request(url, headers={**headers, "Range": "bytes=0-0"}, method="GET")
    try:
        with urlopen(request, timeout=TIMEOUT_SECONDS) as response:
            return None if 200 <= response.status < 400 else f"{url}: HTTP {response.status}"
    except HTTPError as error:
        return f"{url}: HTTP {error.code}"
    except URLError as error:
        return f"{url}: {error.reason}"


def main():
    urls = catalog_urls()
    with ThreadPoolExecutor(max_workers=8) as executor:
        failures = [result for result in executor.map(check_url, urls) if result is not None]

    if failures:
        print("\n".join(failures), file=sys.stderr)
        return 1

    print(f"{len(urls)} liens documentaires valides.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
