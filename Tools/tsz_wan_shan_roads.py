"""Transport Department surface roads at Wong Tai Sin and Tsz Wan Shan."""

# The roadside destination follows the public layby used by GMB 37A. The two
# covered terminus lanes require openings in the existing building massing.
ITINERARIES = (
    ('Wong Tai Sin → Tsz Wan Shan North', [
        'TD_102715', 'TD_102761', 'TD_261466', 'TD_102817', 'TD_102828', 'TD_103823',
        'TD_102822', 'TD_102798', 'TD_102788', 'TD_102787', 'TD_102748', 'TD_102785',
        'TD_103279', 'TD_103373', 'TD_103420', 'TD_103419', 'TD_271929', 'TD_103418',
        'TD_103272', 'TD_103409', 'TD_103366', 'TD_109834', 'TD_103394', 'TD_261450',
        'TD_104123', 'TD_103367', 'TD_103350', 'TD_103349', '-TD_104112', 'TD_103370',
        '-TD_103351', '-TD_103276', '-TD_103403',
    ]),
)

# Fill the missing westbound Lung Cheung Road link between retained TD_103948
# and TD_102876. Both joins are on the same surveyed carriageway.
CONNECTION_SOURCE_IDS = ('TD_103948', 'TD_103847', 'TD_102876')
SOURCE_IDS = ('TD_103847',)
WIDTHS = {'TD_103847': 12.0}
