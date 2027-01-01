"""Bake the Tai Po District roads and scenery from the government extracts, offline. Bake Sha Tin and Sai Kung first."""
import shapely as sh
from shapely.geometry import Polygon

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery, hillside_trees, standing

PREFIX = "tai-po"
SOURCES = {
    "tai-po-source": "db53f2b99b85f05b453a719149ae91ce79af2a0e53d57c8ea34320527ba509be",
    "tai-po-building-source": "539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65",
    # for Route Twisk, which leads on into it
    "tsuen-wan-district-source": "3d5d34d30019cf0a956be47214d5749d183b27ca241b7695a31317fda71f5587",
    # for the trees, which keep out of the neighbours' buildings
    "sha-tin-district-building-source": "07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d",
    "sai-kung-building-source": "87edefaa67fa2bfdcedb6784d7ed76aaed104dcd70f31d4509cba1c751b4c899",
    "tsuen-wan-district-building-source": "87276680aae1364cef482223e4fbec28adfa7bd4cbab7b57ba5de6e15178282d",
}
# The signed sections that fix each guided circuit, out and back.
DRIVES = (
    ((59245, -59222, -58295), (58960, 60302, 60394)),  # Tai Po Market and Fu Heng
    ((61597, 57565, 58465), (57033, 58780, 60573, 61598)),  # Tai Mei Tuk and Tai Po Centre
    ((59762, 58391, 59692), (273723, 57914, 59270, 58928, 59825)),  # Tai Wo and Wo Hop Shek
    ((164360, 58891, 58774), (61750, 58808, 61734, 164358)),  # Pak Shek Kok and Tai Po Market
)
# Viaducts over the edge of a road. They keep their level instead of being joined to it.
APART = {
    (263001, 263214),  # Heung Yuen Wai Highway beside a lane
    (57896, 58776),  # Fanling Highway beside Tai Po Road
    (263443, 296040), (263443, 296240),  # the viaduct from Wo Hop Shek along a slip road of Fanling Highway
}
PROMENADES = (sh.box(-1400, -18700, 3300, -16400),)  # Tai Po New Town


def area():
    return network.Area(
        ground.pinned("tai-po-source", SOURCES),
        network.kowloon_roads() | network.baked_roads("sha-tin-district") | network.baked_roads("sai-kung"),
        start=57538, drives=DRIVES,
        beyond=network.surveyed_roads(ground.pinned("tsuen-wan-district-source", SOURCES)), loose=79, apart=frozenset(APART))


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district)
    outline = Polygon(district.survey["boundary"])
    sh.prepare(outline)
    scenery = compile_scenery(
        table["roads"], district, ground.pinned("tai-po-building-source", SOURCES)["buildings"],
        within=outline.contains, promenades=PROMENADES, hillside=hillside_trees(table["roads"], 57538),
        occupied=standing(*(ground.pinned(f"{name}-building-source", SOURCES)["buildings"] for name in ("sha-tin-district", "sai-kung", "tsuen-wan-district"))))
    network.publish(PREFIX, SOURCES | ground.SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
