# 1,000,000 random plates

| | Plates | Pockets checked | Plates with a mistake | Pockets left solid | Plates with no pockets |
| --- | --- | --- | --- | --- | --- |
| **Everything** | 1,000,000 | 19,604,521 | 0 | 0 | 112,037 |

By pattern:

| | Plates | Pockets checked | Plates with a mistake | Pockets left solid | Plates with no pockets |
| --- | --- | --- | --- | --- | --- |
| Hexagon | 111,111 | 2,668,596 | 0 | 0 | 11,787 |
| Square | 111,111 | 2,501,879 | 0 | 0 | 11,760 |
| Diamond | 111,112 | 2,512,146 | 0 | 0 | 11,761 |
| Isogrid | 111,111 | 2,460,012 | 0 | 0 | 11,606 |
| Triangle | 111,111 | 1,413,739 | 0 | 0 | 16,269 |
| Voronoi | 111,111 | 2,445,288 | 0 | 0 | 11,454 |
| Spokes | 111,111 | 2,331,981 | 0 | 0 | 11,639 |
| Circle | 111,111 | 2,622,767 | 0 | 0 | 14,191 |
| Frame | 111,111 | 648,113 | 0 | 0 | 11,570 |

By kind of extra strut:

| | Plates | Pockets checked | Plates with a mistake | Pockets left solid | Plates with no pockets |
| --- | --- | --- | --- | --- | --- |
| Pattern only | 199,998 | 3,815,240 | 0 | 0 | 19,440 |
| Hole to hole | 199,998 | 3,939,051 | 0 | 0 | 20,233 |
| Drawn lines | 200,005 | 3,861,921 | 0 | 0 | 22,907 |
| Drawn arcs | 200,001 | 3,903,356 | 0 | 0 | 22,496 |
| Everything | 199,998 | 4,084,953 | 0 | 0 | 26,961 |

Struts per hole: 2 on 200,292 plates, 3 on 199,827 plates, 4 on 200,511 plates, 5 on 199,996 plates, 6 on 199,374 plates.

Outlines: rounded 77,097, ragged 76,870, T 77,087, arched 76,974, chamfered 77,270, rectangle 76,787, U 76,451, notched 77,004, polygon 76,624, slot 77,489, disc 76,650, L 76,892, bar 76,805.

- **Plates with a mistake** broke a rule by more than 0.005 mm.
- **Pockets left solid** are ones BluePocket could not outline cleanly, so it skipped them rather than cut them wrong.
- **Plates with no pockets** had random settings that left no room, such as heavy struts on a tiny plate.
- Strut width, border, hole ring, corner radius and pocket size are random on every plate. Symmetry, solid areas, rotated plates and trying several layouts are mixed in.
