# Reproduce the visual references

These are static offline reference HTML/CSS templates rendered to JPEG. They are not application UI code or a functional prototype. Runtime should be native .NET MAUI + SkiaSharp, data-driven, using Good.Frame companion integration.

Use Python 3.10+, a checkout of Good.Merge.Content at the pin in [asset provenance](../ASSET-PROVENANCE.md), and a 2× screenshot renderer. For example, from a checkout of Good.Merge:

```sh
git clone https://github.com/phillipfisher/Good.Merge.Content ../Good.Merge.Content
git -C ../Good.Merge.Content checkout 802d9b648b7eeb5f2528641a437fbb3496839872
python -m pip install playwright
python -m playwright install chromium
python docs/design/source/render.py --content ../Good.Merge.Content
```

The checked-in images were rendered using the alternative GTK3/WebKitGTK 4.1 renderer because Chromium was unavailable in the design environment. On a Linux desktop/X11 or a configured virtual display, install GTK3, WebKitGTK 4.1, GLib, Cairo and Pillow; run:

```sh
GDK_SCALE=2 python docs/design/source/render_webkit.py --content ../Good.Merge.Content
```

Use an isolated local renderer only, with standard sandbox enabled where supported. The tool loads local trusted fixture HTML, no network access or external pages. For a subset use `--only 01-home 17-merge-board`; full render also updates screen-index and render-check. Both backends share the same markup/style source; font metrics and native control appearance can differ by renderer. The screenshots exclude OS status/navigation bars and use representative logical sizes. Intentional vertical scroll in lists/sheets is allowed; verify remaining content via source. Final native layout and behavior require runtime testing. Validation checks asset decoding, viewport, horizontal page overflow and 36 square board cells for the Garden fixture; render-check lists scrolling/clipping observations.
