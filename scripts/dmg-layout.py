#!/usr/bin/env python3
"""Writes Resources/dmg/DS_Store: where Finder puts the window and the icons of the disk image. Only needed after a change of the layout.

  python3 -m venv /tmp/layout && /tmp/layout/bin/pip install ds_store mac_alias
  /tmp/layout/bin/python scripts/dmg-layout.py <the mounted image, with the picture in .background/back.tiff>
"""
import os, shutil, sys
from ds_store import DSStore
from mac_alias import Alias

volume = sys.argv[1]
here = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Resources/dmg/DS_Store")
if os.path.exists(here):
    os.remove(here)
with DSStore.open(here, "w+") as d:
    d["."]["vSrn"] = ("long", 1)
    d["."]["icvl"] = ("type", b"icnv")
    d["."]["bwsp"] = {"ShowStatusBar": False, "ShowToolbar": False, "ShowTabView": False, "ShowPathbar": False, "ShowSidebar": False, "ContainerShowSidebar": False, "PreviewPaneVisibility": False, "SidebarWidth": 0, "WindowBounds": "{{240, 240}, {640, 468}}"}
    d["."]["icvp"] = {"viewOptionsVersion": 1, "backgroundType": 2, "backgroundColorRed": 1.0, "backgroundColorGreen": 1.0, "backgroundColorBlue": 1.0,
                      "backgroundImageAlias": Alias.for_file(os.path.join(volume, ".background/back.tiff")).to_bytes(),
                      "gridOffsetX": 0.0, "gridOffsetY": 0.0, "gridSpacing": 100.0, "arrangeBy": "none", "showIconPreview": False, "showItemInfo": False, "labelOnBottom": True, "textSize": 13.0, "iconSize": 112.0, "scrollPositionX": 0.0, "scrollPositionY": 0.0}
    d["MacCrew.app"]["Iloc"] = (170, 218)
    d["Applications"]["Iloc"] = (470, 218)
print("wrote", here)
