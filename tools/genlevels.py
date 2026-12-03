# Builds the hand-designed levels with rectangle helpers (no alignment mistakes), then
# emits sim/Levels.data.cs. Re-run after editing: python3 genlevels.py > ../sim/...
import sys
class G:
    def __init__(s, w, h): s.w, s.h = w, h; s.g = [[' ']*w for _ in range(h)]
    def rect(s, x0, y0, x1, y1, ch='#'):
        for y in range(max(0,y0), min(s.h,y1+1)):
            for x in range(max(0,x0), min(s.w,x1+1)): s.g[y][x] = ch
    def put(s, x, y, ch): s.g[y][x] = ch
    def ground(s, x0, x1, top): s.rect(x0, top, x1, s.h-1)
    def rows(s): return [''.join(r).rstrip() for r in s.g]

levels = {}

# ---------- STORY 1: The Garden Path (tutorial: run, jump, climb, web, blaster, stomp)
g = G(150, 18)
g.ground(0, 30, 14); g.put(3,13,'1'); g.put(5,13,'2')
g.put(14,13,'a')
g.rect(20,10,26,10,'-'); g.put(23,9,'B')
g.ground(34, 60, 14)                         # pit 31-33 (fall)
g.rect(40,9,40,13); g.rect(41,9,47,9)        # wall to climb + ceiling shelf
g.put(44,13,'a'); g.put(52,13,'a')
g.rect(56,8,60,13)                           # tall block, climb it
g.ground(61, 66, 16); g.rect(61,15,66,15,'^')  # spike trench, web over it
g.rect(58,2,72,2)                            # ceiling to web from
g.ground(67, 95, 14); g.put(70,13,'C')
g.rect(76,11,82,11,'-'); g.put(79,10,'w')
g.put(86,13,'t')
g.rect(90,9,95,13); g.put(92,8,'a')
g.ground(100, 149, 14)                       # gap 96-99
g.rect(96,4,110,4)                           # ceiling for web swing across gap
g.put(105,13,'a'); g.put(112,13,'a'); g.put(118,6,'w')
g.rect(124,10,130,10,'-'); g.put(127,9,'H')
g.rect(138,6,138,13); g.put(144,13,'G')
levels['Story1'] = g.rows()

# ---------- STORY 2: Hollow Log (cave: ceilings, turrets, saber)
g = G(160, 18)
g.rect(0,0,159,1)                            # cave ceiling
g.ground(0, 25, 14); g.put(2,13,'1'); g.put(4,13,'2')
g.put(10,12,'S'); g.rect(8,13,12,13)
g.put(18,13,'a'); g.put(22,13,'a')
g.rect(26,8,40,8)                            # low ceiling corridor overhead
g.ground(26, 40, 16); g.rect(26,15,40,15,'^')  # spike floor: crawl the ceiling!
g.put(33,9,' ')
g.ground(41, 70, 14); g.put(45,13,'C')
g.put(50,13,'t'); g.rect(55,10,62,10,'-'); g.put(58,9,'a')
g.put(66,5,'w'); g.put(68,7,'w')
g.rect(71,6,74,13); g.ground(71,74,14)
g.ground(75, 82, 17)                         # bottomless pit 75-82
g.ground(83, 110, 14); g.rect(83,9,85,13)
g.put(90,13,'a'); g.put(96,13,'a'); g.put(100,13,'t'); g.put(104,6,'w')
g.rect(106,3,106,10)                         # hanging pillar
g.ground(111, 118, 17); g.rect(111,2,118,2)  # pit with ceiling (web)
g.ground(119, 159, 14); g.put(122,13,'C')
g.rect(126,11,131,11,'-'); g.put(128,10,'B')
g.put(134,13,'a'); g.put(138,13,'a'); g.put(141,13,'t'); g.put(145,8,'w'); g.put(147,10,'w')
g.rect(150,9,159,13); g.put(154,8,'G')
levels['Story2'] = g.rows()

# ---------- STORY 3: Baron Vespa's Hive (vertical climb to the top)
g = G(60, 48)
g.rect(0,0,0,47); g.rect(59,0,59,47); g.ground(0,59,46)
g.put(4,45,'1'); g.put(6,45,'2'); g.put(10,45,'H')
g.put(20,45,'a'); g.put(30,45,'a'); g.put(50,45,'t')
g.rect(12,40,24,40,'-'); g.rect(30,37,44,37); g.put(36,36,'a')
g.rect(48,40,58,40,'-'); g.put(53,39,'B')
g.rect(1,33,14,33); g.put(6,32,'C'); g.put(20,31,'w')
g.rect(22,30,34,30,'-'); g.put(28,29,'a')
g.rect(40,27,58,27); g.put(50,26,'t'); g.put(44,26,'a')
g.rect(18,22,30,22); g.rect(24,23,24,26,'^')
g.put(10,20,'w'); g.put(35,19,'w')
g.rect(1,17,10,17); g.put(5,16,'S'); g.put(3,16,'C')
g.rect(14,14,40,14,'-'); g.put(26,13,'a'); g.put(34,13,'a')
g.rect(44,11,58,11); g.put(52,10,'t')
g.put(20,8,'w'); g.put(30,6,'w'); g.put(40,7,'w')
g.rect(22,4,38,4); g.put(30,3,'G')
levels['Story3'] = g.rows()

# ---------- PARKOUR 1: Dewdrop Dash
g = G(140, 18)
g.ground(0,8,14); g.put(3,13,'1'); g.put(5,13,'2')
g.ground(9,20,17); g.rect(9,16,20,16,'^')
g.rect(12,11,14,11); g.rect(18,9,20,9)
g.ground(21,26,14); g.rect(24,6,26,13)
g.rect(27,2,45,2); g.ground(27,45,17); g.rect(27,16,45,16,'^')   # web swing corridor
g.ground(46,52,14); g.put(48,13,'C')
g.rect(53,4,53,15); g.rect(58,0,58,10); g.rect(63,4,63,15)       # zigzag wall jumps
g.ground(53,64,17); g.rect(54,16,62,16,'^')
g.ground(64,72,14)
g.rect(73,12,74,12,'-'); g.rect(78,10,79,10,'-'); g.rect(83,8,84,8,'-'); g.rect(88,10,89,10,'-')
g.ground(73,92,17); g.rect(73,16,92,16,'^')
g.ground(93,100,14); g.put(96,13,'C')
g.rect(101,5,120,5); g.ground(101,120,17); g.rect(101,16,120,16,'^'); g.rect(110,6,110,9,'^')
g.ground(121,139,14); g.put(134,13,'G')
levels['Parkour1'] = g.rows()

# ---------- PARKOUR 2: Chimney Climb (vertical)
g = G(30, 50)
g.rect(0,0,0,49); g.rect(29,0,29,49); g.ground(0,29,48)
g.put(3,47,'1'); g.put(5,47,'2')
for i,y in enumerate(range(42, 6, -6)):
    if i % 2 == 0: g.rect(1,y,18,y)
    else: g.rect(11,y,28,y)
    g.rect(9 if i%2==0 else 19, y-3, 9 if i%2==0 else 19, y-1, '^') if i>1 else None
g.put(25,23,'C')
g.rect(10,3,20,3); g.put(15,2,'G')
levels['Parkour2'] = g.rows()

# ---------- ARENA 1: The Flowerpot (waves / versus). Ledges are <= 3 tiles apart so
# CPU spiders can path between them with plain jumps.
g = G(52, 26)
g.rect(0,0,51,0); g.rect(0,0,0,25); g.rect(51,0,51,25); g.ground(0,51,23)
g.rect(22,23,29,25,' '); g.rect(22,25,29,25,'^')    # center pit
g.put(6,22,'1'); g.put(45,22,'2'); g.put(12,22,'3'); g.put(39,22,'4')
g.rect(5,20,15,20,'-'); g.rect(36,20,46,20,'-'); g.put(10,19,'H'); g.put(41,19,'H')
g.rect(18,17,33,17); g.put(25,16,'S')
g.rect(1,14,10,14,'-'); g.rect(41,14,50,14,'-'); g.put(4,13,'B'); g.put(47,13,'B')
g.rect(12,11,20,11,'-'); g.rect(31,11,39,11,'-')
g.rect(23,6,28,8)
g.put(3,2,'E'); g.put(48,2,'E'); g.put(25,2,'E')
levels['Arena1'] = g.rows()

# ---------- ARENA 2: Tangled Roots
g = G(60, 30)
g.rect(0,0,59,0); g.rect(0,0,0,29); g.rect(59,0,59,29); g.ground(0,59,27)
g.put(4,26,'1'); g.put(55,26,'2'); g.put(10,26,'3'); g.put(49,26,'4')
g.rect(13,24,20,24); g.rect(39,24,46,24)
g.rect(27,21,32,26); g.put(29,20,'S')
g.rect(4,21,12,21,'-'); g.rect(47,21,55,21,'-'); g.put(8,20,'H'); g.put(51,20,'H')
g.rect(14,18,22,18,'-'); g.rect(37,18,45,18,'-')
g.rect(20,15,26,15); g.rect(33,15,39,15); g.put(23,14,'B'); g.put(36,14,'B')
g.rect(6,12,14,12,'-'); g.rect(45,12,53,12,'-')
g.rect(27,9,32,9); g.rect(16,6,16,10); g.rect(43,6,43,10)
g.put(4,2,'E'); g.put(55,2,'E'); g.put(29,2,'E')
levels['Arena2'] = g.rows()

# ---------- ARENA 3: The Hive Pit (amber, vertical, wax shelves around a spike pit)
g = G(56, 30)
g.rect(0,0,55,0); g.rect(0,0,0,29); g.rect(55,0,55,29); g.ground(0,55,27)
g.rect(20,27,35,29,' '); g.rect(20,29,35,29,'^')     # wide spike pit in the middle
g.put(4,26,'1'); g.put(51,26,'2'); g.put(9,26,'3'); g.put(46,26,'4')
g.rect(14,24,19,24); g.rect(36,24,41,24)               # pit-edge steps
g.rect(22,21,33,21,'-'); g.put(27,20,'H')              # branch over the pit
g.rect(5,18,13,18); g.rect(42,18,50,18); g.put(9,17,'B'); g.put(46,17,'B')
g.rect(17,15,24,15,'-'); g.rect(31,15,38,15,'-')
g.rect(25,11,30,12); g.put(27,10,'S')
g.rect(3,11,9,11,'-'); g.rect(46,11,52,11,'-')
g.rect(12,6,12,9); g.rect(43,6,43,9)
g.put(5,2,'E'); g.put(50,2,'E'); g.put(27,4,'E')
levels['Arena3'] = g.rows()

out = sys.stdout
out.write("// <auto-generated> by tools/genlevels.py (python3 tools/genlevels.py > sim/Levels.data.cs) -- edit that script, not this file.\n")
out.write("namespace SpiderCore;\n\npublic static partial class Levels\n{\n")
for name, rows in levels.items():
    out.write(f"    // Property, not field: field initializer order across partial files is undefined.\n    private static string[] {name}Rows => new[]\n    {{\n")
    for r in rows: out.write(f"        \"{r}\",\n")
    out.write("    };\n\n")
out.write("}\n")
