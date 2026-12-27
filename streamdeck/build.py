# Profil Stream Deck « Endurance Manager · Racing » (Stream Deck MK.2, 15 touches), maquette validée par Nathan le
# 24/11/2026 : https://claude.ai/artifact/Gi7MJDFribekYZYFzec85g
#
# Fabrique « Endurance Manager Racing.streamDeckProfile » à côté de ce fichier : python3 streamdeck/build.py
# (dépendance : cairosvg pour dessiner les touches). Le fichier produit est commité : les pilotes le double-cliquent.
#
# Toutes les touches de réglage sont des boutons dynamiques de SimHub 9.13.6 (plugin Stream Deck « Simhub dynamic
# button », livré dans SimHub\_Addons\StreamDeckPlugins, Stream Deck 7.6 ou plus) : image SVG, valeur en direct
# (formule), image verte quand la condition est vraie, appui = rôle « EM - … » du moteur de commandes ou « EM - Profil N » du Control Mapper
# (créés par le plugin, modules Black box sur boutons / Réglages voiture en course). Dossiers et retour : actions de
# Stream Deck.
#
# Style (Nathan, 26/12/2026, d'après un Stream Deck d'exemple) : onglet de couleur en haut, valeur blanche au milieu,
# petit mot de couleur dessous ; une couleur par famille (Voiture rouge, Stand orange, Énergie bleu, Pneus jaune,
# Poste vert, Caméra bleu ciel). Les dossiers sont pleins de la couleur de leur famille.
import io
import base64
import json
import re
import os
import uuid
import zipfile

import cairosvg

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "Endurance Manager Racing.streamDeckProfile")

FAM = {"car": "#A78BFA", "stand": "#FB7A1C", "tyre": "#F9CF1B", "post": "#34D399", "cam": "#5FBEFA", "w": "#E6EBF1", "auto": "#38BDF8",
       "danger": "#FF1A1A", "energy": "#38BDF8", "ratio": "#2DD4BF", "wing": "#FDBA74", "grille": "#FACC15", "press": "#A3E635"}
# The Endurance Manager logo supplied by Nathan on 26/11/2026, resized for the deck.
with open(os.path.join(HERE, "em-logo.jpg"), "rb") as logo:
    EM_LOGO = base64.b64encode(logo.read()).decode("ascii")

I = {
    "sec": "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8M12 2v2.5M12 19.5V22M2 12h2.5M19.5 12H22M4.9 4.9l1.8 1.8M17.3 17.3l1.8 1.8M4.9 19.1l1.8-1.8M17.3 6.7l1.8-1.8",
    "inter": "M8 5.5a3.5 3.5 0 0 1 6 1.5M8 2v1.2M3.5 6.5h1.2M4.6 3.6l.9.9M7 19h10a4 4 0 0 0 0-8a5.5 5.5 0 0 0-10.4 1.6A3.2 3.2 0 0 0 7 19z",
    "pluie": "M7 15h10a4 4 0 0 0 0-8a5.5 5.5 0 0 0-10.4 1.6A3.2 3.2 0 0 0 7 15zM8 18l-1 3M12 18l-1 3M16 18l-1 3",
    "stop": "M4 4h16v16H4zM9.5 17V7h3.5a3 3 0 0 1 0 6H9.5",
    "lim": "M4 17a8 8 0 1 1 16 0M12 17l4.5-5M7 17h.01M17 17h.01",
    "car": "M3 16v-3l2.5-4.5h9L19 13h2v3M2 16h20M5.5 16a2 2 0 1 0 4 0M14.5 16a2 2 0 1 0 4 0",
    "stand": "M14.7 6.3a4 4 0 0 0 5 5L12 19a2.1 2.1 0 0 1-3-3l7.7-7.7zM15 3.5a4 4 0 0 1 5.5 5.5",
    "tyre": "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0M8 12a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 3v3M12 18v3M3 12h3M18 12h3",
    "lights": "M11 5c-4 0-7 3-7 7s3 7 7 7zM14 7.5h7M14 12h7M14 16.5h7",
    "wiper": "M3 18a9 9 0 0 1 18 0M12 18L6.5 8.5",
    "cam": "M3 7.5h4l2-2.5h6l2 2.5h4V19H3zM12 10a3.2 3.2 0 1 0 0 6.4a3.2 3.2 0 1 0 0-6.4",
    "seat": "M8 3h4l-1.2 10H18v4H7zM9 21h8M5 9v8",
    "brake": "M4 12a8 8 0 1 0 16 0a8 8 0 1 0-16 0M10 12a2 2 0 1 0 4 0a2 2 0 1 0-4 0M12 6.5v.01M17.5 12h.01M12 17.5v.01M6.5 12h.01",
    "repair": "M12 3l8 3v6c0 5-3.5 8-8 9c-4.5-1-8-4-8-9V6zM12 9v6M9 12h6",
    "flash": "M13 2L5 14h6l-1 8l8-12h-6z",
    "energy": "M3 7.5h15.5v9H3zM21 10.5v3M11.5 9l-2.5 3h4l-2.5 3",
    "fuel": "M4 21V5h9v16M3 21h11M13 9h3l2 2v6a1.5 1.5 0 0 0 3 0V8l-3-3M6.5 8.5h4",
    "press": "M12 4a8 8 0 1 0 0 16a8 8 0 1 0 0-16M12 12l3.5-3.5M8 15.5h8",
    "aero": "M2.5 8.5h19l-2 3.5h-15zM8 12v6M16 12v6M6 18h4M14 18h4",
    "driver": "M4 15a8 8 0 0 1 16-2.5V17H8.5A4.5 4.5 0 0 1 4 15zM12 10.5h8",
    "more": "M5 12h.01M12 12h.01M19 12h.01",
    "up": "M6 15l6-6 6 6",
    "down": "M6 9l6 6 6-6",
    "four": "M5 4h4v7H5zM15 4h4v7h-4zM5 13h4v7H5zM15 13h4v7h-4z",
    "back": "M10 6l-6 6 6 6M4 12h10a5 5 0 0 1 5 5v1",
    "mirror": "M3 8h18v8H3zM12 16v4M8 20h8",
    "replay": "M4 12a8 8 0 1 0 2.3-5.7M4 4v4h4M10 9l5 3-5 3z",
    "vr": "M3 8h18v8h-6l-3-3-3 3H3z",
    "chip": "M6 6h12v12H6zM9 9h6v6H9zM9 2v4M15 2v4M9 18v4M15 18v4M2 9h4M2 15h4M18 9h4M18 15h4",
    "next": "M3 12h18M14 5l7 7-7 7",
    "mouse": "M12 3a6 6 0 0 1 6 6v6a6 6 0 0 1-12 0V9a6 6 0 0 1 6-6M12 7v4",
    "eye": "M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12zM12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6",
    "zoom": "M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14M15 15l6 6",
    "tag": "M3 3h8l10 10-8 8L3 11zM7 7h.01",
    "aperture": "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M12 2l3 8M22 12l-8 3M12 22l-3-8M2 12l8-3",
    "turnr": "M20 8a9 9 0 1 0 0 9M20 2v7h-7",
    "tiltl": "M20 18L4 10M4 16v-6h6",
    "tiltr": "M4 18l16-8M20 16v-6h-6",
    "left": "M21 12H3M10 5l-7 7 7 7",
    "right": "M3 12h18M14 5l7 7-7 7",
    "steer": "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M3 9l9 4 9-4M12 13v9",
    "onboard": "M2 7h20l-3 13H5zM8 7l2-4h4l2 4M8 17q4-8 8 0",
    "chase": "M2 18l2-7 4-5h8l4 5 2 7v3h-4v-2H6v2H2zM5 13h5M14 13h5",
    "broadcast": "M2 7h14v13H2zM16 11l6-4v13l-6-4M4 3q5-4 10 0",
    "orbit": "M17 4a9 9 0 1 0 4 12M17 1v6h6M8 9h8v6H8z",
    "move": "M12 2v20M2 12h20M9 5l3-3 3 3M19 9l3 3-3 3M9 19l3 3 3-3M5 9l-3 3 3 3",
    "target": "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M12 5v4M12 15v4M5 12h4M15 12h4",
    "play": "M6 3l15 9-15 9z",
    "reverse": "M18 3L3 12l15 9z",
    "square": "M5 5h14v14H5z",
    "pause": "M6 4h4v16H6zM14 4h4v16h-4z",
    "rewind": "M12 5L2 12l10 7zM22 5l-10 7 10 7z",
    "forward": "M2 5l10 7-10 7zM12 5l10 7-10 7z",
    "slow": "M3 5l11 7-11 7zM19 5v14",
    "reset": "M4 8a9 9 0 1 1 0 9M4 2v7h7",
    "clock": "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M12 6v6l5 3",
    "width": "M2 12h20M7 7l-5 5 5 5M17 7l5 5-5 5",
    "none": "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M5 5l14 14",
}


def esc(t):
    return t.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


# Style of the keys (Nathan, 26/12/2026, from an example Stream Deck he liked): a dark key with a coloured tab on top
# (black text), the value big and white in the middle, a small coloured word under it. Coloured families fill the
# whole key (tyres yellow, repairs red, ducts orange, wings light orange). Fonts are bold; SimHub writes the live
# values over the image, in the space the drawing leaves free.
CARD, EDGE, EMPTY = "#101720", "#2B3543", "#151B24"
GREEN, GOLD, GREY = "#3ECF8E", "#E7B653", "#5F6A6E"
# Words on a switched-off key: light enough to read on the dark key (4.5:1 at least, Nathan, 27/12/2026).
MUTED = "#9AA6B2"
FONT = 'font-family="Verdana, DejaVu Sans, Arial" font-weight="bold"'


def txt(x, y, value, size, fill, italic=False, anchor="middle"):
    style = ' font-style="italic"' if italic else ""
    return f'<text x="{x}" y="{y}" {FONT}{style} font-size="{size}" fill="{fill}" text-anchor="{anchor}">{esc(value)}</text>'


def fit(value, width, largest):
    """The largest font size (bold Verdana is wide) that keeps a word inside width pixels."""
    return max(9, min(largest, int(width / max(1, len(value)) / 0.66)))


def card(body, fill=CARD, edge=EDGE, edge_w=2):
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144">'
            f'<rect x="1.5" y="1.5" width="141" height="141" rx="16" fill="{fill}" stroke="{edge}" stroke-width="{edge_w}"/>'
            + body + "</svg>")


def tab(label, color, text="#0B0F14"):
    label = label.upper()
    return (f'<rect x="3" y="3" width="138" height="34" rx="14" fill="{color}"/>'
            + txt(72, 26, label, fit(label, 126, 15), text))


def glyph(icon, color, size=44, y=None):
    k = size / 24
    y = 52 if y is None else y
    return (f'<g transform="translate({72 - size / 2} {y}) scale({k})"><path d="{I[icon]}" fill="none" stroke="{color}" '
            f'stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/></g>')


def svg_key(icon=None, label="", value="", fam="w", kind="", live=False, big=False, sub=""):
    """One key, 144 × 144. live: the middle stays free for the value SimHub writes; sub = the small word under it."""
    color = FAM.get(fam, fam)
    edge, edge_w, ink, subc = EDGE, 2, "#FFFFFF", color
    if kind == "back":
        return card('<rect x="44" y="44" width="56" height="56" rx="12" fill="#FFFFFF"/>' + txt(72, 82, "<", 28, "#000000"), fill="#000000")
    if kind == "home":
        # All white with a big black house: the way home stands out from « < » (Nathan, 27/12/2026).
        return card('<path d="M44 78L72 50L100 78M52 72V102H92V72" fill="none" stroke="#000000" stroke-width="7" stroke-linejoin="round"/>'
                    + txt(72, 128, "ACCUEIL", 15, "#000000"), fill="#FFFFFF", edge="#FFFFFF")
    if kind == "next":
        # « > » with what the next page holds (label, then sub in grey) (Nathan, 27/12/2026).
        return card('<rect x="44" y="26" width="56" height="56" rx="12" fill="#FFFFFF"/>' + txt(72, 64, ">", 28, "#000000")
                    + (txt(72, 108, label.upper(), fit(label, 124, 14), "#FFFFFF") if label else "")
                    + (txt(72, 128, sub.upper(), fit(sub, 124, 11), "#8B98A5") if sub else ""), fill="#000000")
    if kind == "empty":
        return card("", fill=EMPTY, edge="#262F3B")
    if kind in ("disabled", "pm_disabled"):
        color, ink, subc, edge = GREY, "#7C878C", GREY, "#262F3B"
    elif kind == "active":
        color, edge, edge_w, subc = GREEN, GREEN, 3, GREEN
    elif kind == "recommended":
        color, edge, edge_w, subc = GOLD, GOLD, 3, GOLD
    elif kind == "auto":
        color, edge, edge_w, subc = FAM["auto"], FAM["auto"], 3, FAM["auto"]
    elif kind == "danger":
        color, edge, edge_w, subc = FAM["danger"], FAM["danger"], 3, FAM["danger"]
    elif kind == "warning":
        color, edge, edge_w, subc = FAM["stand"], FAM["stand"], 3, FAM["stand"]
    if kind == "folder":
        # A folder opens a page: like the example's « < » and « > », a black key with the icon in a white square, its
        # name and edge in the family's colour (Nathan, 27/12/2026). « w » folders (Châssis, Moteur) stay white.
        name = label.upper()
        return card('<rect x="40" y="18" width="64" height="64" rx="14" fill="#FFFFFF"/>' + (glyph(icon, "#000000", 40, 30) if icon else "")
                    + txt(72, 116, name, fit(name, 130, 16), color), fill="#000000", edge=color, edge_w=3)
    body = tab(label, color) if label else ""
    if kind in ("pm", "pm_disabled"):
        body += txt(72, 104, "+" if icon == "up" else "−", 64, ink)
        if sub:
            body += txt(72, 128, sub.upper(), fit(sub, 120, 13), subc)
        return card(body, edge=edge, edge_w=edge_w)
    if icon and not live:
        body += glyph(icon, color, 40 if value else 50, 46 if value else 50)
    elif icon and live:
        body += glyph(icon, color, 26, 42)
    if value and not live and value.strip() in ("+", "−", "-", "›"):
        body += txt(72, 104 if not icon else 118, {"-": "−"}.get(value.strip(), value.strip()), 56 if not icon else 30, ink)
    elif value and not live:
        lines = value.upper().split("\n")
        fs = min(fit(max(lines, key=len), 124, 18 if icon else 24), int(56 / len(lines)))
        y = (110 if icon else 96 - (fs + 3) * (len(lines) - 1) / 2 + fs / 3)
        for line in lines:
            body += txt(72, round(y), line, fs, ink)
            y += fs + 3
    if sub:
        body += txt(72, 128, sub.upper(), fit(sub, 120, 13), subc)
    return card(body, edge=edge, edge_w=edge_w)


class Profile:
    def __init__(self):
        self.pages = {}
        self.images = {}
        self.preview = {}

    def image(self, svg):
        name = "Images/" + str(uuid.uuid5(uuid.NAMESPACE_URL, svg)).upper() + ".png"
        if name not in self.images:
            self.images[name] = cairosvg.svg2png(bytestring=svg.encode("utf-8"), output_width=144, output_height=144)
        return name


def state(image, title="", show=False, size=16):
    return {"Image": image, "FontSize": size, "FontStyle": "Bold", "TitleAlignment": "bottom", "TitleColor": "#FFFFFF",
            "ShowTitle": show, "FontUnderline": False, "Title": title, "FontFamily": "Verdana"}


def pid(name):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "em-streamdeck/" + name))


# Key kinds, each returning a Stream Deck action (needs the profile for its images).
# SimHub dynamic buttons (Stream Deck plugin « Simhub dynamic button », shipped with SimHub 9.13.6 in
# _Addons/StreamDeckPlugins, needs Stream Deck 7.6). The whole button (states, images, live text, action) is kept in
# the Stream Deck action's settings, in the format SimHub exports (.shsdb), read from SimHub's templates and from a
# button made by Nathan on 24/11/2026 (press = Control Mapper role: ActionMode 3, ControlMapperRoleName).
def b64svg(svg):
    return base64.b64encode(svg.encode("utf-8")).decode("ascii")


def icon_style(svg, font_size=14, live=False, margin=None, text_color="#FFFFFFFF"):
    return {"ReverseIconColors": False, "IconMarginLeft": 0, "IconMarginTop": 0, "IconMarginRight": 0, "IconMarginBottom": 0,
            "TextMarginBottom": margin if margin is not None else (26 if live else 10), "LabelVerticalAlignment": 2, "Image": b64svg(svg), "UseBlinkingBorderColor": False,
            "UseBlinkingIconBackgroundColor": False, "UseBlinkingIconForegroundColor": False, "UseBlinkingTextColor": False,
            "BlinkingDuration": 500, "BlinkingTwoPhases": False, "BlinkingOffDuration": 500, "BlinkingIconBackgroundColor": "#FF000000",
            "BlinkingIconForegroundColor": "#00FFFFFF", "BlinkingTextColor": "#FFFF0000", "Bold": True, "Italic": False,
            "BorderColor": "#FF000000", "BlinkingBorderColor": "#FFFF0000", "BorderThickness": 0, "EnableBlinking": False,
            "FontSize": font_size, "IconBackgroundColor": "#FF000000", "IconForegroundColor": "#00FFFFFF", "LabelFont": "Arial",
            "TextColor": text_color, "IconAlpha": 100.0}


def sid(*parts):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "em-streamdeck-dyn/" + "/".join(parts)))


def dynamic(key, off_svg, r="", formula="", on_svg=None, on_when="", size=26, sample="", variants=(), margin=None, ink="#FFFFFFFF", long_r=""):
    """One dynamic button: base image, optional live text at the bottom (NCalc formula), optional second image while
    on_when is true, press = Control Mapper role r. long_r: a long press runs that role, a short one runs r (Nathan,
    27/12/2026). A variant (image, condition, True) blinks its red edge while the condition holds."""
    def make(p):
        first = {"actionMode": 0, "labelMode": 3 if formula else 0, "iconMode": 0,
                 "OnPress": {"ActionMode": 3, "ControlMapperRoleName": r} if r and not long_r else {},
                 "OnShortPress": {"ActionMode": 3, "ControlMapperRoleName": r} if r and long_r else {},
                 "OnLongPress": {"ActionMode": 3, "ControlMapperRoleName": long_r} if long_r else {},
                 "HasActionOverrides": False, "ButtonRenderer": {"IconStyle": icon_style(off_svg, font_size=size, live=bool(formula), margin=margin, text_color=ink)}, "StaticLabel": "",
                 "Uid": sid(key, "0"), "StateTitle": "Button state", "DisplayStateTitle": "Default state",
                 "IsEnabledExpression": {"Expression": ""}, "IsConditional": False}
        if formula:
            first["RichLabel"] = [{"Formula": {"Expression": formula}, "Format": 0, "Size": 100.0}]
        states = [first]
        conditional_states = ([(on_svg, on_when)] if on_svg and on_when else []) + list(variants)
        for index, (variant_svg, variant_when, *blink) in enumerate(conditional_states, 1):
            # SimHub conditional states inherit the default label in mode 2.
            on_style = {"Overrides": ["Image"], "Image": b64svg(variant_svg)}
            if blink and blink[0]:
                # An alert (penalty to serve this lap, fewer than 4 new sets): SimHub blinks the key's red edge.
                on_style = {"Overrides": ["Image", "EnableBlinking", "UseBlinkingBorderColor", "BorderThickness", "BlinkingBorderColor"],
                            "Image": b64svg(variant_svg), "EnableBlinking": True, "UseBlinkingBorderColor": True, "BorderThickness": 6,
                            "BlinkingBorderColor": "#FFFF1A1A"}
            active = {"actionMode": 0, "labelMode": 2, "iconMode": 0, "HasActionOverrides": False,
                      "ButtonRenderer": {"IconStyle": on_style},
                      "Uid": sid(key, str(index)), "StateTitle": "Button state", "DisplayStateTitle": "Button state",
                      "IsEnabledExpression": {"Expression": variant_when}, "IsConditional": True}
            states.append(active)
        button = {"StreamDeckButtonSetting": {"FromModel": None, "DesignWidth": 144, "DesignHeight": 144,
                                              "SettingsBuilder": {"Settings": [], "IsEditMode": False, "Prefix": None},
                                              "StateToggleMode": 1 if len(states) > 1 else 0, "Target": 1, "Uid": sid(key, "setting"),
                                              "FormatVersion": 1, "States": states},
                  "Uid": sid(key, "instance"), "ModelId": None, "InstanceMode": 0, "SettingsValues": {}, "SettingsValuesOf": ""}
        return {"Plugin": {"UUID": "com.wotever.simhubdynamicbutton", "Name": "Simhub dynamic button", "Version": "1.6"},
                "Resources": None, "Settings": button, "State": 0, "Name": key,
                # A custom Stream Deck image overrides the plugin renderer (confirmed on physical MK.2).
                # Leave the action icon at its default; artwork belongs exclusively to SimHub.
                "States": [{k: v for k, v in state(None).items() if k != "Image"}], "LinkedTitle": False,
                "UUID": "com.wotever.simhubdynamicbutton", "ActionID": sid(key, "action"),
                "EMPreview": {"off": p.image(off_svg), "size": size, "sample": sample, "formula": formula, "on_when": on_when, "on": p.image(on_svg) if on_svg and on_when else None, "variants": [(p.image(v[0]), v[1]) for v in variants],
                               "margin": margin if margin is not None else (26 if formula else 10), "ink": ink}}
    return make


def action(r, icon, label, value="", fam="cam", big=""):
    """An action (camera, poste, Nathan 27/12/2026): no tab, a big white icon (or a big sign), its full name in the
    family's colour under it, one or two lines. Settings keep their tab."""
    words = (label + " " + value).strip() if value in ("−", "+", "") else ""
    lines = [words] if words else [label, value]
    body = glyph(icon, "#FFFFFF", 54, 22) if icon else txt(72, 72, big, 60, "#FFFFFF")
    y = 112 if len(lines) == 1 else 104
    for line in lines:
        body += txt(72, y, line.upper(), fit(line, 128, 15), FAM[fam])
        y += 18
    return dynamic(r + label + value, card(body), r=r)


def role(r, icon=None, label="", value="", fam="w", kind=""):
    return dynamic(r + label + value, svg_key(icon, label, value, fam, kind), r=r)


def live(title_prop, icon=None, label="", fam="w", r="", state_prop="", fmt="", active_when_on=False, kind="", size=15, formula_override="", sample="", sub=""):
    """A key showing a SimHub property live at the bottom; its press runs role r (if any); green while state_prop is on."""
    formula = ""
    if title_prop and title_prop == state_prop:
        # On/off (limiteur, phares, essuie-glace) : la touche passe au vert, sans texte.
        title_prop, active_when_on = "", True
    if title_prop:
        formula = f"format([{title_prop}], '0')" if fmt == ":0" else f"isnull([{title_prop}], '—')"
    formula = formula_override or formula
    # Live values get the centre of the key; icons remain on state-only controls.
    if formula and fam != "tyre":
        icon = None
    off = svg_key(icon, label, "", fam, kind, live=bool(formula), sub=sub)
    on = svg_key(icon, label, "", fam, "active", live=bool(formula), sub=sub) if active_when_on and state_prop else None
    return dynamic(label + r + (state_prop or title_prop), off, r=r, formula=formula, on_svg=on, on_when=f"[{state_prop}]" if on else "",
                   size=min(size, 15), sample=sample, margin=(34 if sub else 26) if formula else None,
                   variants=[(svg_key(icon, label, "", fam, "disabled", live=True, sub=sub),
                              f"isnull([{title_prop}], '—') = '—'")] if title_prop else [])


def folder(target, icon=None, label="", value="", fam="w"):
    def make(p):
        return {"Plugin": {"UUID": "com.elgato.streamdeck.profile.openchild", "Name": "Create Folder", "Version": "1.0"},
                "Resources": None, "Settings": {"ProfileUUID": pid(target)}, "State": 0, "Name": label,
                "States": [state(p.image(svg_key(icon, label, value, fam, "folder")))], "LinkedTitle": False,
                "UUID": "com.elgato.streamdeck.profile.openchild", "ActionID": str(uuid.uuid5(uuid.NAMESPACE_URL, "folder" + target))}
    return make


def back(kind="back"):
    """Back to the page that opened this one: « < », or the house when that page is the Accueil (Stand page)."""
    def make(p):
        return {"Plugin": {"UUID": "com.elgato.streamdeck.profile.backtoparent", "Name": "Open Parent Folder", "Version": "1.0"},
                "Resources": None, "Settings": {}, "State": 0, "Name": "Accueil" if kind == "home" else "Retour",
                "States": [state(p.image(svg_key(None, "", "", "w", kind)))], "LinkedTitle": False,
                "UUID": "com.elgato.streamdeck.profile.backtoparent", "ActionID": "retour"}
    return make


def step_label(r):
    name = r.split(" - ")[-1]
    for prefix, label in (("Coupure TC", "TC CUT"), ("TC glisse", "TC SLIP"), ("Antiroulis avant", "ARB AV"), ("Antiroulis arrière", "ARB AR"), ("Carto moteur", "CARTO"), ("Régénération", "RECHARGE"), ("Répartition", "RÉPARTITION"), ("Migration", "MIGRATION"), ("Énergie", "ÉNERGIE"), ("Pressions", "PRESSIONS"), ("Ratio", "RATIO"), ("Aileron", "AILERON")):
        if name.startswith(prefix):
            return label
    return name.split()[0]


def step_button(r, fam, icon, sub="", long_r=""):
    label = step_label(r)
    props = {"TC": "TC", "TC CUT": "CoupureTC", "TC SLIP": "GlisseTC", "ABS": "ABS",
             "ARB AV": "AntiroulisAV", "ARB AR": "AntiroulisAR", "RÉPARTITION": "Repartition",
             "MIGRATION": "Migration", "CARTO": "Carto"}
    prop = props.get(label) if fam == "car" else None
    missing = f"isnull([EnduranceManagerPlugin.Voiture.Reglages.{prop}], '—') = '—'" if prop else ""
    if fam == "car" and label == "RECHARGE":
        missing = "isnull([EnduranceManagerPlugin.StreamDeck.RegenAvailable],0) = 0"
    if fam in ("stand", "energy", "ratio", "press", "wing"):
        if label == "ÉNERGIE":
            missing = "isnull([EnduranceManagerCommandsPlugin.Pit.VE.Percent],-1) < 0 and isnull([EnduranceManagerCommandsPlugin.Pit.Fuel.Litres],-1) < 0"
        elif label == "PRESSIONS":
            missing = "isnull([EnduranceManagerCommandsPlugin.Deck.FLPRESS], '—') = '—'"
        elif label == "RATIO":
            missing = "isnull([EnduranceManagerCommandsPlugin.Pit.Ratio],-1) < 0"
        elif label == "AILERON":
            missing = "isnull([EnduranceManagerCommandsPlugin.Deck.RWING], '—') = '—'"
    return dynamic(r + label, svg_key(icon, label, "", fam, "pm", sub=sub), r=r,
                   on_svg=svg_key(icon, label, "", fam, "pm_disabled", sub=sub) if missing else None, on_when=missing)


def setting_key(label, prop, top, sample, prefix=""):
    """An on-track setting: violet tab, its value big, « SUR <max> » under it from the car's maximum (Nathan, 27/12/2026).
    SimHub draws one text size per key, so the maximum lives in the images, one per possible maximum."""
    c = FAM["car"]
    base = card(tab(label, c))
    variants = []
    if top:
        mx = f"isnull([{EM}StreamDeck.Max.{top}], -1)"
        variants = [(card(tab(label, c) + txt(72, 128, f"SUR {prefix}{m}", 12, c)), f"{mx} = {m}") for m in range(1, 21)]
    return dynamic("reglage-" + prop.split(".")[-1], base, formula=f"isnull([{prop}], '—')", size=22 if len(sample) <= 3 else 16 if len(sample) <= 5 else 13,
                   sample=sample, margin=34, variants=variants)


def pair_key(r, label, prop, sign, top="", prefix="", missing="", key=""):
    """One half of an on-track setting (Nathan, 27/12/2026): two keys per setting, + and −, each showing the value, so
    more settings fit on a page. « SUR n » under it from the car's maximum when it is known."""
    c = FAM["car"]
    def art(kind="", extra=""):
        col = GREY if kind == "disabled" else c
        return card(tab(label, col) + txt(72, 68, "+" if sign > 0 else "−", 34, col) + extra, edge="#262F3B" if kind == "disabled" else EDGE)
    missing = missing or f"isnull([{prop}], '—') = '—'"
    variants = []
    if top:
        mx = f"isnull([{EM}StreamDeck.Max.{top}], -1)"
        variants = [(art("", txt(72, 136, f"SUR {prefix}{m}", 16, c)), f"{mx} = {m}") for m in range(1, 21)]
    return dynamic(key or r + label, art(), r=r, formula=f"isnull([{prop}], '—')", size=15, sample="", margin=24,
                   on_svg=art("disabled"), on_when=missing, variants=variants)


def plus(r, fam, sub=""):
    return step_button(r, fam, "up", sub)


def minus(r, fam, sub=""):
    return step_button(r, fam, "down", sub)


EM = "EnduranceManagerPlugin."
ENGINE = "EnduranceManagerCommandsPlugin."
GD = "DataCorePlugin.GameData."
V = "EM - Voiture - "
S = "EM - Stand - "
C = "EM - Caméra - "
P = "EM - Poste - "


WEATHER = {1: "#FACC15", 2: "#9DAEC2", 3: "#38BDF8"}


def profile_key(n, icon):
    # The whole key in the weather's colour (sec yellow, inter grey, pluie blue), black icon and name (renamable);
    # white edge and « ACTIF » pill when applied, gold edge and « CONSEILLÉ » when advised (Nathan, 27/12/2026).
    prefix = EM + f"Profils.{n}."
    c = WEATHER[n]
    def art(state=""):
        edge, ew = ("#FFFFFF", 6) if state.startswith("actif") else (GOLD, 6) if state == "conseillé" else (c, 2)
        body = txt(72, 26, f"PROFIL {n}", 13, "#0B0F14") + glyph(icon, "#0B0F14", 34, 34)
        if state:
            word = "ACTIF" if state.startswith("actif") else "CONSEILLÉ"
            body += '<rect x="30" y="112" width="84" height="22" rx="7" fill="#0B0F14"/>' + txt(72, 128, word, 12, "#FFFFFF")
        return card(body, fill=c, edge=edge, edge_w=ew)
    return dynamic(f"Profil {n}", art(), r=f"EM - Profil {n}", formula=f"[{prefix}DeckNom]", size=13, sample=("Sec", "Inter", "Pluie")[n-1],
                   margin=36, ink="#FF0B0F14",
                   on_svg=art("actif"), on_when=f"[{prefix}Actif] and [{prefix}Conseille]",
                   variants=[(art("actif"), f"[{prefix}Actif] and not [{prefix}Conseille]"),
                             (art("conseillé"), f"[{prefix}Conseille] and not [{prefix}Actif]")])


def pit_request_key():
    # Orange « STAND » tab and a big PIT, as the example's « PIT · STAND » key; the whole key orange with « DEMANDÉ »
    # once the stop is asked (Nathan, 27/12/2026). Text and colour are in the image: no live label.
    def art(kind):
        if kind == "on":
            return card(txt(72, 30, "STAND", 15, "#0B0F14") + txt(72, 96, "PIT", 46, "#0B0F14") + txt(72, 128, "DEMANDÉ", 13, "#0B0F14"),
                        fill=FAM["stand"], edge=FAM["stand"])
        if kind == "off":
            return card(tab("Stand", FAM["stand"]) + txt(72, 96, "PIT", 46, "#FFFFFF") + txt(72, 128, "APPUI = DEMANDER", 12, FAM["wing"]))
        return card(tab("Stand", GREY) + txt(72, 96, "PIT", 46, "#7C878C") + txt(72, 130, "INDISPONIBLE", 16, MUTED), edge="#262F3B")
    prop = EM + "StreamDeck.PitRequestState"
    return dynamic("demande-stand", art(""), r=V + "Demande d'arrêt",
                   on_svg=art("on"), on_when=f"[{prop}] = 1",
                   variants=[(art("off"), f"[{prop}] = 0")])


def switch_art(icon, label, value, color=None, value_size=None):
    """An on/off key: dark when off, the whole key in the state's colour when on (Nathan, 27/12/2026: « plein = actif »)."""
    on = color is not None
    fill, ink = (color, "#0B0F14") if on else (CARD, "#FFFFFF")
    if value == "—":
        return card(txt(72, 30, label, fit(label, 128, 15), "#7C878C") + glyph(icon, "#5F6A6E", 40, 40) + txt(72, 124, "—", 30, "#7C878C"), edge="#262F3B")
    return card(txt(72, 30, label, fit(label, 128, 15), ink) + glyph(icon, ink if on else "#CBD5E1", 40, 40)
                + txt(72, 124, value, value_size or fit(value, 128, 36), ink), fill=fill, edge=fill if on else EDGE)


def wiper_key():
    prop = EM + "StreamDeck.WiperState"
    def art(value, color=None):
        return switch_art("wiper", "ESSUIE-GLACE", value, color)
    return dynamic("wipers", art("—"), r=V + "Essuie-glace",
                   on_svg=art("AUTO", FAM["auto"]), on_when=f"[{prop}] = 1",
                   variants=[(art("OFF"), f"[{prop}] = 0"),
                             (art("LENT", GREEN), f"[{prop}] = 2"),
                             (art("RAPIDE", FAM["stand"]), f"[{prop}] = 3")])


def limiter_key():
    prop = GD + "PitLimiterOn"
    return dynamic("limiteur", switch_art("lim", "LIMITEUR", "OFF"), r=V + "Limiteur",
                   on_svg=switch_art("lim", "LIMITEUR", "ON", GREEN), on_when=f"[{prop}]")


def headlights_key():
    # LMU gives ON, or OFF/AUTO (off and automatic are one state for the game).
    text = EM + "StreamDeck.HeadlightsText"
    return dynamic("phares", switch_art("lights", "PHARES", "—"), r=V + "Phares",
                   on_svg=switch_art("lights", "PHARES", "ON", "#F8FAFC"), on_when=f"[{text}] = 'ON'",
                   variants=[(switch_art("lights", "PHARES", "OFF/AUTO", value_size=24), f"[{text}] = 'OFF/AUTO'")])


def flash_key():
    # An action like the camera's (no white square: that is a folder), yellow while flashing (Nathan, 27/12/2026).
    def art(on):
        if on:
            return card(glyph("flash", "#0B0F14", 54, 22) + txt(72, 112, "APPEL", 15, "#0B0F14"), fill="#FACC15", edge="#FACC15")
        return card(glyph("flash", "#FFFFFF", 54, 22) + txt(72, 112, "APPEL", 15, "#FACC15"))
    return dynamic("appel-phares", art(False), r=V + "Appel de phares", on_svg=art(True), on_when=f"[{ENGINE}Deck.Flash]")


def repairs_key(key):
    # Same key on the Accueil and the Stand page (Nathan, 27/12/2026): all red to repair everything, a red title for the
    # bodywork only, calm grey for nothing.
    short = ENGINE + "Pit.Damage.Short"
    def art(value):
        shield = lambda c: glyph("repair", c, 40, 44)
        if value == "TOUT":
            return card(txt(72, 30, "RÉPARATION", 16, "#FFFFFF") + shield("#FFFFFF") + txt(72, 126, "TOUT", 26, "#FFFFFF"), fill=FAM["danger"], edge=FAM["danger"])
        if value == "CARROSS.":
            return card(tab("Réparation", FAM["danger"]) + shield(FAM["danger"]) + txt(72, 126, "CARROSSERIE", fit("CARROSSERIE", 128, 22), "#FFFFFF"))
        if value == "AUCUNE":
            return card(tab("Réparation", "#9DAEC2") + shield("#9DAEC2") + txt(72, 126, "AUCUNE", 24, "#FFFFFF"))
        return card(tab("Réparation", GREY) + shield(GREY) + txt(72, 126, "—", 26, "#7C878C"), edge="#262F3B")
    return dynamic(key, art("—"), r=S + "Réparations choix suivant en boucle",
                   on_svg=art("TOUT"), on_when=f"[{short}] = 'TOUT'",
                   variants=[(art("CARROSS."), f"[{short}] = 'CARROSS.'"), (art("AUCUNE"), f"[{short}] = 'AUCUNE'")])


def penalty_key():
    # Green title when clear; red title as soon as a penalty waits, even 2 or 3 laps ahead; the whole key red, its edge
    # blinking, on the last lap (Nathan, 27/12/2026). Two lines: the type, then laps · OUI/NON.
    typ, label, pending, estimate = [EM + "StreamDeck.Penalty." + x for x in ("Type", "Text", "Pending", "EstimatedLaps")]
    native, native_text, serve = [ENGINE + "Pit.StopGo." + x for x in ("LapsLeft", "DeckText", "Serve")]
    formula = f"if([{typ}] = 'SG', if(isnull([{native}],-1) >= 0, [{native_text}], [{label}] + if([{serve}] = 1, ' · OUI', if([{serve}] = 0, ' · NON', ''))), [{label}])"
    urgent = f"if([{typ}] = 'SG' and isnull([{native}],-1) >= 0, [{native}] <= 1, isnull([{estimate}],-1) >= 0 and [{estimate}] <= 1)"
    clear = card(tab("Pénalité", GREEN))
    waiting = card(tab("Pénalité", FAM["danger"]), edge=FAM["danger"], edge_w=3)
    last = card(txt(72, 28, "PÉNALITÉ", 15, "#FFFFFF"), fill=FAM["danger"], edge=FAM["danger"])
    return dynamic("penalties", card(tab("Pénalité", "#E6EBF1")), r=S + "Stop & Go effectuer ou reporter", formula=formula, size=11, margin=18,
                   sample="SG\n2 T · NON", on_svg=waiting, on_when=f"[{pending}] and not ({urgent})",
                   variants=[(last, f"[{pending}] and ({urgent})", True), (clear, f"[{typ}] = 'RAS'")])


def tag(text, fam):
    """A key that shows only a label (a value LMU does not give SimHub)."""
    return live("", None, text, fam)


# ── Stand, Stand suite and Énergie: the example's three pages (Nathan, 26/12/2026) ────────────────────────────────────
TYRE_LETTER = {0: "=", 1: "S", 2: "M", 3: "H", 4: "W"}


# The game's compound colours (Nathan's capture, also the black box: BlackBoxPages.cs GommeCouleur): soft white, medium
# yellow, hard red, wet light blue; « = » (keep) grey.
GOMME = {0: "#9DAEC2", 1: "#FFFFFF", 2: "#FFD400", 3: "#E4002B", 4: "#3EC6E8"}


def tyre_art(pos, letter, kind="", code=None):
    # Nathan, 27/12/2026: dark key, the letter in a circle of the compound's colour, edge of the same colour.
    if kind == "disabled":
        ring, letter_ink, edge, title = "#5F6A6E", "#7C878C", "#262F3B", "#7C878C"
    elif code is None:
        ring, letter_ink, edge, title = "#E6EBF1", "#E6EBF1", EDGE, "#FFFFFF"
    else:
        ring, letter_ink, edge, title = GOMME[code], "#FFFFFF" if code == 3 else "#111111", GOMME[code], "#FFFFFF"
    filled = code is not None and kind != "disabled"
    art = (f'<g transform="translate(30 42)"><rect x="3" y="2" width="30" height="48" rx="12" fill="#2B3543"/>'
           f'<ellipse cx="22" cy="26" rx="5" ry="16" fill="none" stroke="{ring}" stroke-width="3"/>'
           f'<circle cx="62" cy="26" r="19" fill="{ring if filled else "none"}" stroke="{ring}" stroke-width="4"/>'
           f'<text x="62" y="33" {FONT} font-size="20" fill="{letter_ink if filled else ring}" text-anchor="middle">{letter}</text></g>')
    return card(txt(72, 30, pos, 16, title, italic=True) + art, edge=edge, edge_w=3 if code is not None else 2)


MOUNTED = {"S": 1, "M": 2, "H": 3, "W": 4}


def keep_art(pos, code):
    # « Garder » with a small dot of the compound on the car (Nathan, 27/12/2026).
    c = GOMME[code]
    art = (f'<g transform="translate(30 42)"><rect x="3" y="2" width="30" height="48" rx="12" fill="#2B3543"/>'
           f'<ellipse cx="22" cy="26" rx="5" ry="16" fill="none" stroke="{GOMME[0]}" stroke-width="3"/>'
           f'<circle cx="62" cy="26" r="19" fill="{GOMME[0]}"/><text x="62" y="33" {FONT} font-size="20" fill="#111111" text-anchor="middle">=</text>'
           f'<circle cx="80" cy="44" r="11" fill="{c}" stroke="#111111" stroke-width="2"/>'
           f'<text x="80" y="49" {FONT} font-size="13" fill="{"#FFFFFF" if code == 3 else "#111111"}" text-anchor="middle">{TYRE_LETTER[code]}</text></g>')
    return card(txt(72, 30, pos, 16, "#FFFFFF", italic=True) + art, edge=GOMME[0], edge_w=3)


def tyre_key(wheel, pos, r):
    # Live compound name at the bottom; the letter in the circle follows the menu's compound. « GARDER M » and a dot of
    # the compound on the car when the menu keeps the tyres.
    compound = ENGINE + f"Pit.Tyre.{wheel}.Compound"
    mounted = f"isnull([{EM}StreamDeck.Pneus.{pos}.GommeMontee], '')"
    keep = f"[{compound}] = 0"
    return dynamic("pneu-" + wheel, tyre_art(pos, "?"), r=r,
                   formula=f"if(isnull([{compound}], -1) = 0 and {mounted} <> '', 'GARDER ' + {mounted}, isnull([{ENGINE}Pit.Tyre.{wheel}.Name], '—'))",
                   size=9, sample={"FL": "MEDIUM", "FR": "SOFT", "RL": "HARD", "RR": "SOFT"}[wheel], margin=12,
                   variants=[(tyre_art(pos, letter, code=code), f"[{compound}] = {code}" + (f" and {mounted} = ''" if code == 0 else ""))
                             for code, letter in TYRE_LETTER.items()]
                   + [(keep_art(pos, code), f"{keep} and {mounted} = '{m}'") for m, code in MOUNTED.items()]
                   + [(tyre_art(pos, "—", "disabled"), f"isnull([{compound}], -1) < 0")])


def four_tyres_key():
    # Like the wheels: dark key, tab and big letter in the game's compound colour, « ≠ » when they differ (Nathan, 27/12/2026).
    name = f"isnull([{ENGINE}Pit.Tyres.Name], '—')"
    def art(code="", letter="?"):
        if code == "disabled":
            return card(tab("4 pneus", GREY) + '<circle cx="72" cy="80" r="30" fill="none" stroke="#5F6A6E" stroke-width="4"/>'
                        + txt(72, 93, "—", 36, "#7C878C"), edge="#262F3B")
        c = GOMME[code] if code is not None else "#E6EBF1"
        return card(tab("4 pneus", c) + f'<circle cx="72" cy="80" r="30" fill="{c}"/>'
                    + txt(72, 93, letter, 36, "#FFFFFF" if code == 3 else "#111111"), edge=c, edge_w=3)
    names = {0: "GARDER", 1: "SOFT", 2: "MEDIUM", 3: "HARD", 4: "PLUIE"}
    return dynamic("pneus-4", art(None, "?"), r=S + "Pneus 4 roues gomme suivante en boucle", formula=name,
                   size=9, sample="MEDIUM", margin=10,
                   variants=[(art(code, TYRE_LETTER[code]), f"{name} = '{n}'") for code, n in names.items()]
                   + [(art(None, "≠"), f"{name} = 'MIXTE'"), (art("disabled"), f"{name} = '—'")])


def coloured_key(key, label, fill, r, prop, sample, inner=None, ink="#FF111111", icon_svg="", label_ink="#111111"):
    """A key filled with its colour (repairs red, ducts orange, wings light orange, grille yellow): name on top,
    drawing or tag in the middle, live value at the bottom."""
    def art(kind=""):
        f, t = (fill, label_ink) if kind != "disabled" else ("#3A3F44", "#7C878C")
        middle = icon_svg.replace("INK", t)
        if inner:
            middle = (f'<rect x="18" y="45" width="108" height="46" rx="10" fill="{CARD if kind != "disabled" else "#2A2F34"}"/>'
                      + txt(72, 79, inner, 30, "#FFFFFF" if kind != "disabled" else "#7C878C"))
        return card(txt(72, 30, label, fit(label, 128, 16), t) + middle, fill=f, edge=f)
    return dynamic(key, art(), r=r, formula=f"isnull([{prop}], '—')", size=9, sample=sample, margin=12, ink=ink,
                   on_svg=art("disabled"), on_when=f"isnull([{prop}], '—') = '—'")


WING_FRONT = ('<g fill="INK"><path d="M37 86L65 84L76 60L85 62L78 84L107 86L102 93H42Z"/><path d="M60 78L71 58L77 60L68 80Z"/></g>')
WING_REAR = ('<g stroke="INK" stroke-width="4" fill="none"><rect x="38" y="52" width="68" height="9" rx="2" fill="INK"/>'
             '<path d="M45 61L53 90M99 61L91 90M62 61V82M82 61V82M58 82H86"/></g>')
GRILLE = ('<g transform="translate(40 48)" fill="none" stroke="INK"><path d="M4 4H60L52 36H12Z" stroke-width="5" stroke-linejoin="round"/>'
          '<path d="M14 14H50M16 21H48M18 28H46" stroke-width="3"/></g>')


def ducts_key(side, r, prop):
    # « Air freins » with a big AV or AR: what the brake ducts do, said plainly (Nathan, 27/12/2026). A pit setting:
    # dark key, coloured tab.
    def art(kind=""):
        c, ink, edge = (FAM["stand"], "#FFFFFF", EDGE) if kind != "disabled" else (GREY, "#7C878C", "#262F3B")
        return card(tab("Air freins", c) + txt(72, 84, side, 38, ink), edge=edge)
    return dynamic("conduits-" + side.lower(), art(), r=r, formula=f"isnull([{prop}], '—')", size=11, sample="OUVERT", margin=12,
                   on_svg=art("disabled"), on_when=f"isnull([{prop}], '—') = '—'")


def front_wing_key():
    # LMU's pit menu has no front wing row (rear wing only, read 26/12/2026): a grey key with a dash, no press.
    # Nathan, 27/12/2026: say it, « pas dispo avec cette voiture ».
    art = card(txt(72, 30, "AILERON AV", 14, "#7C878C") + WING_FRONT.replace("INK", "#5F6A6E")
               + txt(72, 114, "PAS DISPO", 13, "#9DAEC2") + txt(72, 131, "AVEC CETTE VOITURE", 10, MUTED), fill="#2A2F34", edge="#2A2F34")
    return dynamic("aileron-av", art)


def brakes_key():
    # All red « CHANGER » when the brakes will be changed, dark « GARDER » otherwise (plein = actif, Nathan, 27/12/2026).
    replace = ENGINE + "Pit.Brakes.Replace"
    def disc(c):
        return (f'<g transform="translate(44 36)"><circle cx="28" cy="28" r="18" fill="none" stroke="{c}" stroke-width="6"/>'
                f'<circle cx="28" cy="28" r="6" fill="{c}"/><path d="M44 10A24 24 0 0 1 52 30" fill="none" stroke="{c}" stroke-width="5" stroke-linecap="round"/></g>')
    change = card(txt(72, 28, "FREINS", 15, "#FFFFFF") + disc("#FFFFFF") + txt(72, 126, "CHANGER", 17, "#FFFFFF"), fill=FAM["danger"], edge=FAM["danger"])
    keep = card(txt(72, 28, "FREINS", 15, "#9DAEC2") + disc("#5F6A6E") + txt(72, 126, "GARDER", 17, "#9DAEC2"))
    missing = card(txt(72, 28, "FREINS", 15, "#7C878C") + disc("#5F6A6E") + txt(72, 126, "—", 22, "#7C878C"), edge="#262F3B")
    return dynamic("freins", missing, r=S + "Freins changer ou garder",
                   variants=[(change, f"isnull([{replace}], -1) = 1"), (keep, f"isnull([{replace}], -1) = 0")])


def value_key(key, label, fam, formula, sub, sample, r="", missing="", size=16, sub_color=None, low=""):
    """Tab on top, live value in the middle, a small word under it. low: the whole key turns red and blinks."""
    color = FAM.get(fam, fam)
    def art(kind=""):
        if kind == "disabled":
            return card(tab(label, GREY) + (txt(72, 128, sub.upper(), fit(sub, 120, 13), GREY) if sub else ""), edge="#262F3B")
        if kind == "low":
            red = FAM["danger"]
            return card(txt(72, 28, label.upper(), fit(label, 126, 15), "#FFFFFF")
                        + (txt(72, 128, sub.upper(), fit(sub, 120, 13), "#FFFFFF") if sub else ""), fill=red, edge=red)
        return card(tab(label, color) + (txt(72, 128, sub.upper(), fit(sub, 120, 13), sub_color or color) if sub else ""))
    variants = [(art("low"), low, True)] if low else []
    return dynamic(key, art(), r=r, formula=formula, size=size, sample=sample, margin=34 if sub else 22,
                   on_svg=art("disabled") if missing else None, on_when=missing, variants=variants)


VE = ENGINE + "Pit.VE.Percent"
NO_VE = f"isnull([{VE}],-1) < 0"


def pit_time_key():
    t = EM + "Course.Stands.Estimation.Total_s"
    # Whole seconds, very big, no small word (Nathan, 27/12/2026).
    return value_key("temps-pit", "Temps pit", "stand", f"if(isnull([{t}],-1) < 0, '—', format([{t}], '0') + ' s')", "", "110 s", size=18)


def minimum_key():
    # Energy needed to finish; a press sets it in the menu. All blue once the menu holds enough: « STAND RÉGLÉ »
    # (Nathan, 27/12/2026). Same margin as Refuel.Needed (need + 0.05, rounded up). The value stays white on a dark panel.
    need = EM + "Course.Strategie.VE.NecessaireArrivee_Pct"
    blue = FAM["energy"]
    base = card(tab("Pour finir", blue) + txt(72, 128, "APPUI = RÉGLER", 12, blue))
    ready = card(txt(72, 28, "POUR FINIR", 14, "#0B0F14") + '<rect x="14" y="60" width="116" height="56" rx="12" fill="#0B0F14"/>'
                 + txt(72, 133, "STAND RÉGLÉ", 13, "#0B0F14"), fill=blue, edge=blue)
    return dynamic("energie-minimum", base, r=S + "Énergie pour finir la course",
                   formula=f"if(isnull([{need}],-1) < 0, '—', format([{need}], '0') + ' %')", size=16, sample="64 %", margin=34,
                   variants=[(ready, f"isnull([{need}],-1) >= 0 and isnull([{VE}],-1) >= [{need}] + 0.05")])


def energy_value_key():
    # The level chosen in the menu and, under it, the laps it gives (commands engine, Deck.VE.Text: two lines).
    return value_key("energie-valeur", "Énergie", "energy", f"isnull([{ENGINE}Deck.VE.Text], '—')", "", "100 %\n37 T",
                     missing=NO_VE, size=11)


def energy_step(sign):
    # Short press ±1 %, long press ±10 %, not written on the key (Nathan, 27/12/2026).
    r = S + ("Énergie suivante" if sign > 0 else "Énergie précédente")
    return step_button(r, "energy", "up" if sign > 0 else "down", "+1 %" if sign > 0 else "−1 %",
                       long_r=S + ("Énergie +10" if sign > 0 else "Énergie -10"))


def level_key(r, value, sub, when):
    # A level of the Énergie page, the value alone in big; all blue while the menu holds it (Nathan, 27/12/2026).
    blue = FAM["energy"]
    def art(selected):
        if selected:
            return card(txt(72, 28, "ÉNERGIE", 15, "#0B0F14") + txt(72, 104, value, fit(value, 128, 40), "#0B0F14"), fill=blue, edge=blue)
        return card(tab("Énergie", blue) + txt(72, 104, value, fit(value, 128, 40), "#FFFFFF"))
    return dynamic("niveau-" + value, art(False), r=r, on_svg=art(True), on_when=when)


def new_tyres_key():
    return value_key("pneus-neufs", "Pneus neufs", "stand", f"isnull([{EM}StreamDeck.PneusNeufs], '—')", "Restants", "10",
                     sub_color=FAM["wing"], low=f"[{EM}StreamDeck.PneusNeufsBas]")


def ratio_value_key():
    ratio = ENGINE + "Pit.Ratio"
    # Big value alone (Nathan, 27/12/2026).
    return value_key("ratio-valeur", "Ratio", "ratio", f"[{ENGINE}Deck.Ratio]", "", "0,87", missing=f"isnull([{ratio}],-1) < 0", size=22)


def driver_key():
    # The driver in the menu, then « › » and the one a press picks (Nathan, 27/12/2026). Grey « PILOTE SOLO » alone.
    def art(kind=""):
        if kind == "disabled":
            return card(tab("Pilote solo", GREY), edge="#262F3B")
        return card(tab("Pilote", FAM["w"]))
    return dynamic("pilote", art(), r=S + "Pilote suivant en boucle", formula=f"isnull([{ENGINE}Deck.DriverAndNext], '—')", size=10,
                   sample="N. BOUL.\n› L. DUP…", margin=20, on_svg=art("disabled"), on_when=f"[{ENGINE}Deck.DriverSolo]")


def pressure_value_key():
    return value_key("pressions-valeur", "Pressions", "press", f"isnull([{ENGINE}Deck.FLPRESS], '—')", "kPa · 4 pneus", "131",
                     missing=f"isnull([{ENGINE}Deck.FLPRESS], '—') = '—'", sub_color="#BEF264")


def battery_key():
    # The hybrid battery, read only, beside the recharge (Nathan, 27/12/2026). Grey on a car without hybrid.
    c = FAM["car"]
    missing = f"isnull([{EM}StreamDeck.RegenAvailable],0) = 0"
    return dynamic("batterie", card(tab("Batterie", c)), formula=f"if({missing}, '—', format(isnull([DataCorePlugin.GameData.ERSBatteryPercent], 0), '0') + ' %')",
                   size=18, sample="62 %", margin=26, on_svg=card(tab("Batterie", GREY), edge="#262F3B"), on_when=missing)


def next_page(target, label="", sub=""):
    def make(p):
        return {"Plugin": {"UUID": "com.elgato.streamdeck.profile.openchild", "Name": "Create Folder", "Version": "1.0"},
                "Resources": None, "Settings": {"ProfileUUID": pid(target)}, "State": 0, "Name": target,
                "States": [state(p.image(svg_key(None, label, "", "w", "next", sub=sub)))], "LinkedTitle": False,
                "UUID": "com.elgato.streamdeck.profile.openchild", "ActionID": str(uuid.uuid5(uuid.NAMESPACE_URL, "folder" + target))}
    return make


PAGES = {
    # Positions « colonne,ligne » (5 × 3).
    "Accueil": {
        "0,0": profile_key(1, "sec"), "1,0": profile_key(2, "inter"), "2,0": profile_key(3, "pluie"),
        "4,0": pit_request_key(),
        "3,0": limiter_key(),
        "0,1": folder("Voiture", "chip", "Électronique", "", "car"),
        "1,1": folder("Stand", "stand", "Stand", "", "stand"),
        "2,1": folder("Énergie", "energy", "Énergie", "", "energy"),
        "3,1": folder("Caméra", "cam", "Caméra", "", "cam"),
        "4,1": folder("Poste", "seat", "Poste", "", "post"),
        "0,2": headlights_key(),
        "1,2": wiper_key(),
        "2,2": penalty_key(),
        "3,2": repairs_key("reparation-accueil"),
        "4,2": flash_key(),
    },
    "Stand": {
        "0,0": back("home"),
        "1,0": tyre_key("FL", "AVG", S + "Pneu avant gauche gomme suivante en boucle"),
        "2,0": tyre_key("FR", "AVD", S + "Pneu avant droit gomme suivante en boucle"),
        "3,0": repairs_key("reparation"),
        "4,0": ducts_key("AV", S + "Écopes avant suivantes en boucle", ENGINE + "Deck.FBRAKEDUCT"),
        "0,1": four_tyres_key(),
        "1,1": tyre_key("RL", "ARG", S + "Pneu arrière gauche gomme suivante en boucle"),
        "2,1": tyre_key("RR", "ARD", S + "Pneu arrière droit gomme suivante en boucle"),
        "3,1": minimum_key(),
        "4,1": ducts_key("AR", S + "Écopes arrière suivantes en boucle", ENGINE + "Deck.RBRAKEDUCT"),
        "0,2": pit_time_key(), "1,2": energy_step(-1), "2,2": energy_value_key(), "3,2": energy_step(1),
        "4,2": next_page("Stand suite", "Aéro", "Ratio, freins"),
    },
    "Stand suite": {
        "0,0": back(), "1,0": pit_request_key(), "2,0": new_tyres_key(), "3,0": minimum_key(), "4,0": front_wing_key(),
        "0,1": brakes_key(), "1,1": energy_step(-1), "2,1": energy_value_key(), "3,1": energy_step(1),
        "4,1": value_key("grille", "Grille", "grille", f"isnull([{ENGINE}Deck.GRILLE], '—')", "", "1", r=S + "Calandre suivante en boucle",
                         missing=f"isnull([{ENGINE}Deck.GRILLE], '—') = '—'", size=22),
        "0,2": pit_time_key(),
        "1,2": step_button(S + "Ratio précédent", "ratio", "down", "−0,01"), "2,2": ratio_value_key(),
        "3,2": step_button(S + "Ratio suivant", "ratio", "up", "+0,01"),
        "4,2": coloured_key("aileron-ar", "AILERON AR", FAM["wing"], S + "Aileron suivant en boucle", ENGINE + "Deck.RWING", "P1", icon_svg=WING_REAR),
    },
    "Énergie": {
        # Stream Deck always puts its back key top left (Nathan's MK.2, 27/12/2026); MAX left (it was 100 % twice).
        "0,0": back(),
        "1,0": level_key(S + "Énergie minimum", "0 %", "VIDE", f"[{VE}] = 0"),
        "2,0": level_key(S + "Énergie à 25", "25 %", "QUART", f"[{VE}] = 25"),
        "3,0": level_key(S + "Énergie à 75", "75 %", "3/4", f"[{VE}] = 75"),
        "4,0": level_key(S + "Énergie à 100", "100 %", "PLEIN", f"[{VE}] = 100"),
        "0,1": pit_time_key(), "1,1": energy_step(-1), "2,1": energy_value_key(), "3,1": energy_step(1), "4,1": minimum_key(),
        "0,2": pit_request_key(), "1,2": driver_key(),
        "2,2": step_button(S + "Pressions 4 roues précédentes", "press", "down", "−1 cran"), "3,2": pressure_value_key(),
        "4,2": step_button(S + "Pressions 4 roues suivantes", "press", "up", "+1 cran"),
    },
    "Voiture": {
        # Two keys per on-track setting, + on top and − under it, both showing the value (Nathan, 27/12/2026).
        "0,0": back(), "0,1": next_page("Voiture suite", "Châssis", "ARB, carto, recharge"),
        "1,0": pair_key(V + "TC suivant", "TC", EM + "Voiture.Reglages.TC", 1, "TC"),
        "1,1": pair_key(V + "TC précédent", "TC", EM + "Voiture.Reglages.TC", -1, "TC"),
        "2,0": pair_key(V + "Coupure TC suivant", "TC cut", EM + "Voiture.Reglages.CoupureTC", 1, "TCCut"),
        "2,1": pair_key(V + "Coupure TC précédent", "TC cut", EM + "Voiture.Reglages.CoupureTC", -1, "TCCut"),
        "3,0": pair_key(V + "TC glisse suivant", "TC slip", EM + "Voiture.Reglages.GlisseTC", 1, "TCSlip"),
        "3,1": pair_key(V + "TC glisse précédent", "TC slip", EM + "Voiture.Reglages.GlisseTC", -1, "TCSlip"),
        "4,0": pair_key(V + "ABS suivant", "ABS", EM + "Voiture.Reglages.ABS", 1, "ABS"),
        "4,1": pair_key(V + "ABS précédent", "ABS", EM + "Voiture.Reglages.ABS", -1, "ABS"),
        "1,2": pair_key(V + "Migration vers l'avant", "Migration", EM + "Voiture.Reglages.Migration", 1, "Migration"),
        "2,2": pair_key(V + "Migration vers l'arrière", "Migration", EM + "Voiture.Reglages.Migration", -1, "Migration"),
        "3,2": pair_key(V + "Répartition vers l'avant", "Répartition", EM + "Voiture.Reglages.Repartition", 1),
        "4,2": pair_key(V + "Répartition vers l'arrière", "Répartition", EM + "Voiture.Reglages.Repartition", -1),
    },
    "Voiture suite": {
        "0,0": back(),
        "1,0": pair_key(V + "Antiroulis avant suivant", "ARB AV", EM + "Voiture.Reglages.AntiroulisAV", 1, "ArbAV", "P"),
        "1,1": pair_key(V + "Antiroulis avant précédent", "ARB AV", EM + "Voiture.Reglages.AntiroulisAV", -1, "ArbAV", "P"),
        "2,0": pair_key(V + "Antiroulis arrière suivant", "ARB AR", EM + "Voiture.Reglages.AntiroulisAR", 1, "ArbAR", "P"),
        "2,1": pair_key(V + "Antiroulis arrière précédent", "ARB AR", EM + "Voiture.Reglages.AntiroulisAR", -1, "ArbAR", "P"),
        "3,0": pair_key(V + "Carto moteur suivante", "Carto", EM + "Voiture.Reglages.Carto", 1),
        "3,1": pair_key(V + "Carto moteur précédente", "Carto", EM + "Voiture.Reglages.Carto", -1),
        "4,0": pair_key(V + "Régénération suivante", "Recharge", EM + "StreamDeck.RegenLevelText", 1, missing=f"isnull([{EM}StreamDeck.RegenAvailable],0) = 0", key="recharge-plus"),
        "4,1": pair_key(V + "Régénération précédente", "Recharge", EM + "StreamDeck.RegenLevelText", -1, missing=f"isnull([{EM}StreamDeck.RegenAvailable],0) = 0", key="recharge-moins"),
        "4,2": battery_key(),
    },
    "Caméra": {
        "0,0": back(), "1,0": action(C + "Conduite", "steer", "Conduite", ""), "2,0": action(C + "Embarquée", "onboard", "Embarquée", ""),
        "3,0": action(C + "Poursuite", "chase", "Poursuite", ""), "4,0": action(C + "Spectateur", "broadcast", "Spectateur", ""),
        "0,1": action(C + "Swingman", "orbit", "Swingman", ""), "1,1": action(C + "Voiture précédente", "up", "Voiture", "précédente"),
        "2,1": action(C + "Revenir à ma voiture", "car", "Ma voiture", ""), "3,1": action(C + "Voiture suivante", "down", "Voiture", "suivante"),
        "4,1": action(C + "Changer de vue", "cam", "Changer", "de vue"),
        "0,2": action(C + "Zoom TV -", "down", "Zoom TV", "−"), "1,2": action(C + "Zoom TV +", "up", "Zoom TV", "+"),
        "2,2": folder("Swingman", "orbit", "Réglages swing", "", "cam"), "3,2": folder("Caméra libre", "move", "Libre", "", "cam"),
        "4,2": folder("Replay", "play", "Replay", "", "cam"),
    },
    "Swingman": {
        "0,0": back(), "2,0": action(C + "Swingman haut", "up", "Haut", ""), "2,2": action(C + "Swingman bas", "down", "Bas", ""),
        "1,1": action(C + "Swingman gauche", "left", "Gauche", ""), "3,1": action(C + "Swingman droite", "right", "Droite", ""),
        "1,0": action(C + "Swingman zoom -", "zoom", "Zoom", "−"), "3,0": action(C + "Swingman zoom +", "zoom", "Zoom", "+"),
        "4,0": action(C + "Swingman reset", "reset", "Reset", ""),
        "0,2": action(C + "Regard à gauche", "eye", "Regard", "gauche"), "3,2": action(C + "Regard arrière", "eye", "Regard", "arrière"),
        "4,2": action(C + "Regard à droite", "eye", "Regard", "droite"),
    },
    "Caméra libre": {
        "0,0": back(), "1,0": action(C + "Caméra libre tourner à gauche", "reset", "Tourner", "gauche"),
        "3,0": action(C + "Caméra libre tourner à droite", "turnr", "Tourner", "droite"),
        "0,1": action(C + "Caméra libre monter", "up", "Monter", ""), "0,2": action(C + "Caméra libre descendre", "down", "Descendre", ""),
        "1,1": action(C + "Caméra libre à gauche", "left", "Gauche", ""), "2,0": action(C + "Caméra libre avancer", "up", "Avancer", ""),
        "2,1": action(C + "Caméra libre on/off", "cam", "Libre", "on/off"), "2,2": action(C + "Caméra libre reculer", "down", "Reculer", ""),
        "3,1": action(C + "Caméra libre à droite", "right", "Droite", ""),
        "4,0": action(C + "Caméra libre incliner vers le haut", "up", "Incliner", "haut"),
        "4,1": action(C + "Caméra libre incliner vers le bas", "down", "Incliner", "bas"),
        "1,2": action(C + "Caméra libre recentrer", "target", "Recentrer", ""), "3,2": action(C + "Caméra libre lente", "slow", "Lente", ""),
        "4,2": folder("Objectif", "target", "Objectif", "", "cam"),
    },
    "Objectif": {
        "0,0": back(), "1,0": action(C + "Objectif libre on/off", "cam", "Objectif", "on/off"),
        "0,1": action(C + "Mise au point -", "target", "Mise au point", "−"), "1,1": action(C + "Mise au point +", "target", "Mise au point", "+"),
        "0,2": action(C + "Exposition -", "sec", "Exposition", "−"), "1,2": action(C + "Exposition +", "sec", "Exposition", "+"),
        "2,0": action(C + "Mise au point sur la voiture", "car", "Point", "voiture"),
        "3,1": action(C + "Ouverture -", "aperture", "Ouverture", "−"), "4,1": action(C + "Ouverture +", "aperture", "Ouverture", "+"),
        "3,0": action(C + "Caméra libre pencher à gauche", "tiltl", "Pencher", "gauche"),
        "4,0": action(C + "Caméra libre pencher à droite", "tiltr", "Pencher", "droite"),
        "4,2": action(C + "Caméra libre à la souris", "mouse", "Souris", ""),
    },
    "Replay": {
        # A player's row in the middle, the only row with five free keys (Nathan, 27/12/2026).
        "0,0": back(), "1,0": action(C + "Replay ralenti", "slow", "Ralenti"), "2,0": action(C + "Ralenti instantané", "clock", "Ralenti", "instantané"),
        "3,0": action(C + "Pause du suivi TV", "pause", "Pause", "suivi TV"),
        "0,1": action(C + "Replay retour rapide", "rewind", "Retour"), "1,1": action(C + "Replay lecture arrière", "reverse", "Arrière"),
        "2,1": action(C + "Replay lecture", "play", "Lecture"), "3,1": action(C + "Replay stop", "square", "Stop"),
        "4,1": action(C + "Replay avance rapide", "forward", "Avance"),
        "0,2": action(C + "Garder la caméra TV", "broadcast", "Garder", "caméra TV"), "1,2": action(C + "Zoom TV reset", "reset", "Zoom TV", "reset"),
        "2,2": action(C + "Noms des voitures", "tag", "Noms", "voitures"),
    },
    "Poste": {
        # Actions like the camera's (Nathan, 27/12/2026).
        "0,0": back(), "0,2": action(P + "Rétroviseur", "mirror", "Afficher", "rétro", "post"),
        "1,0": action(P + "FOV vertical -", None, "FOV", "−", "post", "−"), "3,0": action(P + "FOV vertical +", None, "FOV", "+", "post", "+"),
        "1,1": action(P + "Siège avant", "seat", "Siège", "avant", "post"), "3,1": action(P + "Siège arrière", "seat", "Siège", "arrière", "post"),
        "2,0": action(P + "Siège haut", "up", "Siège", "haut", "post"), "2,2": action(P + "Siège bas", "down", "Siège", "bas", "post"),
        "4,0": action(P + "Recentrer la VR", "vr", "Recentrer", "la VR", "post"), "4,2": action(P + "Reset FFB", "steer", "Reset", "FFB", "post"),
        "4,1": folder("Rétros", "mirror", "Régler rétros", "", "post"),
    },
    "Rétros": {
        "0,0": back(), "1,0": folder("Rétro gauche", "mirror", "Gauche", "", "post"), "2,0": folder("Rétro droit", "mirror", "Droit", "", "post"),
        "3,0": folder("Rétro central", "mirror", "Central", "", "post"), "4,0": folder("Rétros tous", "mirror", "Tous", "", "post"),
        "1,1": folder("Largeur", "width", "Largeur", "", "post"), "2,1": folder("Angle central", "target", "Angle", "central", "post"),
    },
}

# The mirror pages: the same cross of four arrows (the layout pilots already know).
for page, prefix in [("Rétro gauche", "Rétro gauche"), ("Rétro droit", "Rétro droit"), ("Rétro central", "Position rétro central"),
                     ("Rétros tous", "Rétros tous"), ("Largeur", "Largeur des rétros"), ("Angle central", "Rétro central")]:
    # The arrows as actions, the mirror's name in the middle of the cross (Nathan, 27/12/2026).
    name = page.upper().split(" ", 1)
    centre = card(glyph("mirror", FAM["post"], 60, 20) + txt(72, 110, name[0], fit(name[0], 128, 14), "#FFFFFF")
                  + (txt(72, 128, name[1], fit(name[1], 128, 14), FAM["post"]) if len(name) > 1 else ""), fill="#000000", edge=FAM["post"], edge_w=3)
    PAGES[page] = {
        "0,0": back(), "2,1": dynamic("retro-centre-" + page, centre),
        "2,0": action(f"{P}{prefix} haut", "up", "Haut", "", "post"), "2,2": action(f"{P}{prefix} bas", "down", "Bas", "", "post"),
        "1,1": action(f"{P}{prefix} gauche", "left", "Gauche", "", "post"), "3,1": action(f"{P}{prefix} droite", "right", "Droite", "", "post"),
    }

# The pages a folder opens: each page's parent is where its folder key is.
CHILDREN = {"Accueil": ["Voiture", "Stand", "Énergie", "Caméra", "Poste"], "Voiture": ["Voiture suite"],
            "Stand": ["Stand suite"], "Caméra": ["Swingman", "Caméra libre", "Replay"], "Caméra libre": ["Objectif"],
            "Poste": ["Rétros"], "Rétros": ["Rétro gauche", "Rétro droit", "Rétro central", "Rétros tous", "Largeur", "Angle central"]}



def build():
    p = Profile()
    root_id = "8F3A6C2E-5B1D-4E7A-9C40-2D6B1E0F7A11"
    default_page = pid("défaut")
    manifests = {}
    for name, keys in PAGES.items():
        actions = {pos: make(p) for pos, make in keys.items()}
        for c in range(5):
            for r in range(3):
                actions.setdefault(f"{c},{r}", None)
        actions = {k: v for k, v in actions.items() if v is not None}
        for pos, a in actions.items():
            # The same key on two pages (Freins, Réparations…) stays two buttons: own ids per page and place.
            if "EMPreview" in a:
                salt = name + "/" + pos + "/"
                a["Settings"] = json.loads(re.sub(r'"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})"',
                                                  lambda m: '"' + str(uuid.uuid5(uuid.NAMESPACE_URL, salt + m.group(1))) + '"',
                                                  json.dumps(a["Settings"], ensure_ascii=False)))
            a["ActionID"] = str(uuid.uuid5(uuid.NAMESPACE_URL, name + "/" + pos + "/" + a["ActionID"]))
            p.preview[a["ActionID"]] = a.pop("EMPreview", {})
        manifests[pid(name)] = {"Controllers": [{"Actions": actions, "Type": "Keypad"}], "Icon": "", "Name": {"Voiture": "Électronique", "Voiture suite": "Châssis et moteur"}.get(name, name)}
    # Audit all pages, including the six mirror subpages.
    ids = set()
    visited = set()
    def visit(page_id):
        if page_id in visited:
            return
        visited.add(page_id)
        assert page_id in manifests, ("Missing folder target", page_id)
        for action in manifests[page_id]["Controllers"][0]["Actions"].values():
            if action["UUID"] == "com.elgato.streamdeck.profile.openchild":
                visit(action["Settings"]["ProfileUUID"])
    visit(pid("Accueil"))
    assert visited == set(manifests), ("Unreachable pages", set(manifests) - visited)
    for page_id, manifest in manifests.items():
        actions = manifest["Controllers"][0]["Actions"]
        assert len(actions) <= 15
        if page_id != pid("Accueil"):
            assert any(a["UUID"] == "com.elgato.streamdeck.profile.backtoparent" for a in actions.values()), manifest["Name"]
            # Stream Deck puts its own back key top left of a folder page and drops one placed elsewhere (27/12/2026).
            backs = [pos for pos, a in actions.items() if a["UUID"] == "com.elgato.streamdeck.profile.backtoparent"]
            assert backs == ["0,0"], (manifest["Name"], "retour ailleurs qu'en haut à gauche", backs)
        for action in actions.values():
            assert action["ActionID"] not in ids
            ids.add(action["ActionID"])
            if action["UUID"] != "com.wotever.simhubdynamicbutton":
                continue
            states = action["Settings"]["StreamDeckButtonSetting"]["States"]
            for conditional in states[1:]:
                assert conditional["labelMode"] == 2 and "RichLabel" not in conditional, action["Name"]
                assert conditional["ButtonRenderer"]["IconStyle"]["Overrides"][0] == "Image", action["Name"]
    manifests[default_page] = {"Controllers": [{"Actions": None, "Type": "Keypad"}], "Icon": "", "Name": ""}
    root = {"Pages": {"Current": pid("Accueil"), "Default": default_page, "Pages": [pid("Accueil")]},
            "Name": "Endurance Manager · Racing", "Version": "3.0", "Device": {"Model": "20GBA9901", "UUID": ""}}
    package = {"DeviceModel": "20GBA9901", "OSType": "Windows", "DeviceSettings": None, "OSVersion": "10.0",
               "RequiredPlugins": ["com.wotever.simhubdynamicbutton"], "AppVersion": "7.6.0.22849", "FormatVersion": 1}
    base = f"Profiles/{root_id}.sdProfile/"
    # Same input, same bytes: fixed dates and order in the archive, so the CI commits the profile only when a key changes.
    class Zip(zipfile.ZipFile):
        def writestr(self, name, data, *args, **kwargs):
            info = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            super().writestr(info, data)
    with Zip(OUT, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("package.json", json.dumps(package, indent=2, ensure_ascii=False))
        z.writestr(base + "manifest.json", json.dumps(root, ensure_ascii=False))
        for page_id, m in manifests.items():
            folder_path = base + "Profiles/" + page_id.upper() + "/"
            z.writestr(folder_path + "manifest.json", json.dumps(m, ensure_ascii=False))
            used = set()
            for a in (m["Controllers"][0]["Actions"] or {}).values():
                for s in a["States"]:
                    if a["UUID"] == "com.wotever.simhubdynamicbutton":
                        assert "Image" not in s, (a["Name"], "custom Stream Deck icon")
                    if s.get("Image"):
                        used.add(s["Image"])
            for img in sorted(used):
                z.writestr(folder_path + img, p.images[img])
    # A preview of each page for the docs and the PR (pages side by side), from the same key images.
    return p, manifests


# What the live titles show in the preview (Stream Deck draws them over the key images).
SAMPLE = {EM + "Profils.1.Titre": "Sec", EM + "Profils.2.Titre": "Inter\nconseillé", EM + "Profils.3.Titre": "Pluie", GD + "PitLimiterOn": "0",
          GD + "HeadlightsActive": "1", GD + "WipersActive": "0", ENGINE + "Pit.Brakes.Short": "Garder", ENGINE + "Pit.Damage.Short": "Toutes",
          EM + "Voiture.Reglages.TC": "4", EM + "Voiture.Reglages.CoupureTC": "3", EM + "Voiture.Reglages.GlisseTC": "2", EM + "StreamDeck.RegenLevelText": "60 kW", EM + "Voiture.Reglages.Migration": "2", EM + "Voiture.Reglages.AntiroulisAV": "P5", EM + "Voiture.Reglages.AntiroulisAR": "P4", EM + "Voiture.Reglages.ABS": "3", EM + "Voiture.Reglages.Carto": "120 kW", EM + "Profils.Actif": "Sec", EM + "Voiture.Reglages.Repartition": "54,2",
          ENGINE + "Pit.VE.Percent": "85", ENGINE + "Deck.Ratio": "0,84", ENGINE + "Deck.FLPRESS": "131", ENGINE + "Pit.Driver.Short": "N. Boul.",
          ENGINE + "Pit.Tyre.FL.Name": "GARDER", ENGINE + "Pit.Tyre.FR.Name": "GARDER", ENGINE + "Pit.Tyre.RL.Name": "GARDER", ENGINE + "Pit.Tyre.RR.Name": "GARDER",
          ENGINE + "Pit.Tyres.Name": "GARDER", ENGINE + "Deck.RWING": "P10", ENGINE + "Deck.GRILLE": "5", ENGINE + "Deck.FBRAKEDUCT": "Ouvert", ENGINE + "Deck.RBRAKEDUCT": "20 %"}
ON = {EM + "Profils.1.Actif", GD + "HeadlightsActive"}
SHOWN = {f"[{ENGINE}Pit.Tyre.{w}.Compound] = {c}" for w, c in (("FL", 2), ("FR", 1), ("RL", 3), ("RR", 1))}
SHOWN.add(f"isnull([{ENGINE}Pit.Tyres.Name], '—') = 'MEDIUM'")
SHOWN.update({f"isnull([{EM}StreamDeck.Max.TC], -1) = 11", f"isnull([{EM}StreamDeck.Max.ArbAV], -1) = 8"})


TEXT_WIDTH = 128


def preview(p, manifests, path):
    from PIL import Image, ImageDraw, ImageFont
    # Arial's metrics (SimHub's LabelFont): Liberation Sans, shipped with Ubuntu's Chrome on the CI runner.
    font_path = "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"
    if not os.path.exists(font_path):
        raise SystemExit("Police Liberation Sans Bold absente (sudo apt-get install fonts-liberation) : l'aperçu mesure les textes avec elle.")
    overflow = []
    order = list(PAGES)
    tiles = []
    for name in order:
        m = manifests[pid(name)]
        sheet = Image.new("RGB", (5 * 152 + 8, 3 * 152 + 8), "#030506")
        for pos, a in (m["Controllers"][0]["Actions"] or {}).items():
            c, r = map(int, pos.split(","))
            meta = p.preview.get(a["ActionID"], {})
            on = meta.get("on") and meta.get("on_when", "").strip("[]") in ON
            image_name = meta["on"] if on else meta.get("off") or a["States"][0]["Image"]
            # The tyres as on Nathan's photo (27/12/2026): medium, soft, hard, soft.
            for variant_image, variant_when in meta.get("variants", []):
                if variant_when in SHOWN:
                    image_name = variant_image
            img = Image.open(io.BytesIO(p.images[image_name])).convert("RGB")
            prop = re.sub(r"^isnull\(\[|^format\(\[|^\[|\].*$", "", meta.get("formula") or "")
            title = meta.get("sample") or SAMPLE.get(prop, "")
            if title:
                d = ImageDraw.Draw(img)
                # Measured on Nathan's MK.2 (27/12/2026): SimHub size 16 = 39 px of 144 in Arial bold, and a line wider
                # than the key is cut at its spaces (« — TOURS » went on two lines over the tab).
                px = round(meta.get("size", 15) * 39 / 16)
                font = ImageFont.truetype(font_path, px)
                lines = []
                for line in title.split("\n"):
                    current = ""
                    for word in line.split(" "):
                        joined = (current + " " + word).strip()
                        if current and d.textlength(joined, font=font) > TEXT_WIDTH:
                            lines.append(current)
                            current = word
                        else:
                            current = joined
                    lines.append(current)
                if len(lines) > len(title.split("\n")) or max(d.textlength(line, font=font) for line in lines) > TEXT_WIDTH:
                    overflow.append(f"{name} · {a['Name']} : {title!r} déborde ({px} px)")
                # SimHub writes the live text from the bottom, above the margin left for the small word under it.
                ink = "#" + meta.get("ink", "#FFFFFFFF")[3:]
                step = round(px * 1.1)
                y = 144 - meta.get("margin", 26) - step * len(lines)
                if y < 30:
                    overflow.append(f"{name} · {a['Name']} : {title!r} monte sur le haut de la touche")
                for line in lines:
                    w = d.textlength(line, font=font)
                    d.text(((144 - w) / 2, y), line, font=font, fill=ink)
                    y += step
            sheet.paste(img, (8 + c * 152, 8 + r * 152))
        tiles.append(sheet)
    w, h = tiles[0].size
    out = Image.new("RGB", (2 * w + 24, ((len(tiles) + 1) // 2) * (h + 24)), "#07090A")
    for i, t in enumerate(tiles):
        out.paste(t, ((i % 2) * (w + 24), (i // 2) * (h + 24)))
    out.save(path)
    # The CI fails on a text the real Stream Deck would cut (D5, 27/12/2026).
    if overflow:
        raise SystemExit("Texte trop grand pour sa touche :\n" + "\n".join(overflow))


if __name__ == "__main__":
    prof, mans = build()
    preview(prof, mans, os.path.join(HERE, "apercu.png"))
    print("écrit :", OUT)
