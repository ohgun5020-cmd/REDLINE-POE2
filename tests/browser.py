"""Offline integration checks against the exact single-file deliverable."""
from pathlib import Path
import json
import os
from playwright.sync_api import sync_playwright

PAGE = Path(__file__).resolve().parents[1] / "REDLINE-PC.html"

def check():
    errors, requests = [], []
    with sync_playwright() as engine:
        browser = engine.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"), headless=True)
        page = browser.new_page(viewport={"width": 1366, "height": 768}, locale="ko-KR", offline=True)
        page.set_default_timeout(3500)
        page.on("pageerror", lambda e: errors.append(str(e)))
        page.on("request", lambda r: requests.append(r.url[:60]))
        page.set_content(PAGE.read_text(encoding="utf-8"))
        el = page.locator
        def text(selector):
            return el(selector).text_content().strip()
        def reset():
            assert el("#report").is_hidden()
            assert not page.input_value("#buylist") and not page.input_value("#directlist")
            assert "그레이트" not in text("#decision")
        def change(value):
            page.fill("#item", value)
            reset()
        def offers():
            page.fill("#buylist", "15엑잘\n10엑잘\n12엑잘")
            page.fill("#directlist", "1엑잘")
        page.click("#examples button[data-query]")
        assert page.input_value("#ilvl") == "82" and page.input_value("#sockets") == "3"
        offers()
        assert "10 엑잘" in text("#buymin") and "그레이트" in text("#decision")
        page.click("#both")
        assert "1 엑잘" in text("#bothmin") and "등급 보류" in text("#decision")
        assert "가격 편차 주의" in text("#bothRows") and "11 엑잘" in text("#bothRows")
        page.click("#instant")
        assert "그레이트" in text("#decision")
        page.click("#both")
        change("슬리버텅")
        assert el("#instant").get_attribute("aria-pressed") == "true"
        assert el("#matches button").count() == 2 and el("#comparison").is_hidden()
        el("#matches button").first.click()
        first = text("#quote")
        offers()
        el("#matches button").last.click()
        reset()
        assert first != text("#quote")
        for value, grade in [(0.99, "옵션 확인"), (1, "굿"), (9.99, "굿"), (10, "그레이트")]:
            page.fill("#buylist", (f"{value}엑잘\n" * 3).strip())
            assert grade in text("#decision")
        for value, warning in [("1엑잘\n205엑잘", "가격 편차"), ("1엑잘", "표본 부족"),
                               ("-1엑잘", "잘못된 가격"), ("0엑잘", "잘못된 가격")]:
            page.fill("#buylist", value)
            assert "등급 보류" in text("#decision") and warning in text("#buyRows")
        change("3홈 전쟁광활")
        assert not page.input_value("#ilvl") and page.input_value("#sockets") == "3"
        for field, value in [("ilvl", "81"), ("quality", "20"), ("sockets", "2"), ("blocked", True)]:
            offers()
            if field == "blocked":
                page.check("#blocked")
            elif field == "sockets":
                page.select_option("#sockets", value)
            else:
                page.fill("#" + field, value)
            reset()
        change("전쟁광 활 82렙 7홈")
        assert "홈" in text("#quote") and el("#comparison").is_hidden()
        for coin in ["엑잘", "제왕", "신성한 오브"]:
            change(coin)
            assert "화폐거래용" in text("#quote")
        snapshot = {"core": {"primary": "divine", "rates": {"exalted": 321}},
                    "lines": [{"id": "chaos", "primaryValue": 0.08}],
                    "items": [{"id": "chaos", "name": "Chaos Orb"}]}
        el("#rateFile").set_input_files({"name": "qa.json", "mimeType": "application/json",
                                          "buffer": json.dumps(snapshot).encode()})
        page.wait_for_function("document.querySelector('#divineRate').textContent.includes('321')")
        change("제왕")
        assert "환율 미확인" in text("#quote")
        el("#resetRates").evaluate("e=>e.click()")
        change("Warmonger Bow 3 sockets")
        page.wait_for_selector("#trade[href]")
        assert el("#trade").get_attribute("href").startswith("https://poe2.kakaogames.com/")
        page.click('[data-view="guide"]')
        page.fill("#area", "발굴터")
        assert "발굴터" in text("#page") and el("#results button").count() >= 2
        page.click("[data-all]")
        assert page.evaluate("""() => {
          const buttons = [...document.querySelectorAll('#results button')];
          const go = () => [...document.querySelectorAll('#page .actions button')];
          if (buttons.length!==250||!go()[0].disabled) return false;
          for (let i=0;i<buttons.length;i++) {
            if (buttons[i].getAttribute('aria-pressed')!=='true' ||
                buttons[i].querySelector('small').textContent!==document.querySelector('#page h2').textContent)
              throw new Error('Page '+i);
            go()[1].click();
          }
          if(!go()[1].disabled)return false;
          for(let j=buttons.length-1;j>0;j--)go()[0].click();
          return go()[0].disabled&&buttons[0].getAttribute('aria-pressed')==='true';
        }""")
        page.click('[data-view="market"]')
        offers()
        sizes = [(round(w/zoom), round(h/zoom)) for w,h in
                 [(1280,720), (1366,768), (1920,1080), (2560,1440)]
                 for zoom in (1,1.25,1.5,1.75,2)] + [(390,844), (320,640)]
        for width,height in sizes:
            page.set_viewport_size({"width": width, "height": height})
            for view in ("market", "guide", "setup"):
                el(f'[data-view="{view}"]').evaluate("e=>e.click()")
                bad = page.evaluate("""() => {
                  const clipped=[...document.querySelectorAll('button, nav, .trade, .minimum, h2')]
                    .filter(e=>e.clientWidth && e.scrollWidth>e.clientWidth+2)
                    .map(e=>e.textContent.slice(0,24));
                  if (document.documentElement.scrollWidth>innerWidth+1) clipped.push('viewport');
                  return clipped.slice(0,5);
                }""")
                assert not bad, (width, height, view, bad)
        assert not errors and not requests, (errors,requests)
        print("Chromium OK. Offer isolation, rates, 250 steps both ways, 22 CSS viewports x 3 tabs, no network.")
        browser.close()

if __name__ == "__main__":
    check()
