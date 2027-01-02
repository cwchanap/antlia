"""Bake the Tai Po District roads and scenery from the government extracts, offline. Bake Sha Tin and Sai Kung first."""
import numpy as np
import shapely as sh
from shapely.geometry import Polygon

import district_ground as ground
import district_network as network
from district_motorways import even_out, raise_flyovers
from district_scenery import compile_scenery, hillside_trees, standing
from district_widths import road_widths

PREFIX = "tai-po"
SOURCES = ground.inputs(
    "tai-po-source", "tai-po-road-widths", "tai-po-building-source",
    "tsuen-wan-district-source",  # for Route Twisk, which leads on into it
    # for the trees, which keep out of the neighbours' buildings
    "sha-tin-district-building-source", "sai-kung-building-source", "tsuen-wan-district-building-source")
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
# The map has only the two mouths of Hoi Ying Road at Sai Sha Road, one of them widened for the junction.
OWN_WIDTHS = {295997: [9.2]}
# The way off Fanling Highway at Wo Hop Shek, where the map of the game ends and the highway seems to go on in it.
NARROWED = {58391: 7.0}
# Motorways climb evenly, and stand on viaducts where the ground falls away below them.
MOTORWAYS = frozenset({"FANLING HIGHWAY", "HEUNG YUEN WAI HIGHWAY", "TOLO HIGHWAY"})
# Both halves of Tai Po Road come down side by side from the spot height of 15.2 mPD at Tolo Highway, one of them on a bridge.
# The distances along each section, and the heights there.
DESCENTS = {57493: ((0, 153), (.35, 5.8)), 57550: ((57, 204), (5.8, .35))}
PROMENADES = (sh.box(-1400, -18700, 3300, -16400),)  # Tai Po New Town


def surveyed(around):
    """The survey and its measured widths beside the roads around it."""
    survey, measured = (ground.pinned(name, SOURCES) for name in ("tai-po-source", "tai-po-road-widths"))
    return survey, road_widths(survey, dict(measured["roads"]) | OWN_WIDTHS, around) | NARROWED


def adjust(net):
    """Raise the flyovers and the motorways to their surveyed heights."""
    surveys = [(name, ground.SOURCES) for name in ("district-elevation-source", "tai-po-survey-source")]
    raise_flyovers(net, surveys)
    even_out(net, MOTORWAYS, surveys)
    for i, (along, height) in DESCENTS.items():
        net.desired[net.paths[i]] = np.interp(net.station[i], along, height)
    # The survey has Tolo Highway lower than the flat ground of the game, which would leave it at the level of the sea.
    net.desired = np.maximum(net.desired, .35)
    return ()


def area():
    kept = network.kowloon_roads() | network.baked_roads("sha-tin-district") | network.baked_roads("sai-kung")
    survey, widths = surveyed(kept)
    return network.Area(
        survey, kept, start=57538, drives=DRIVES, widths=widths,
        viaducts=MOTORWAYS, adjust=adjust,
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
