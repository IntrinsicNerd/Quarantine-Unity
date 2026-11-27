// Names SKIPIT.EXE functions and data in Ghidra. Safe to re-run.
//  1. Function names from Matt Seabrook's disassembly (MIT, reference/seabrook-quarantine): read at run
//     time from the .asm files (the file name is the label, the first %%insn_XXXXXXXX_ is its entry).
//     Provisional names under functions/unresolved/ are skipped.
//  2. Data tables our docs cite as DS:xxxx (docs/TRAFFIC.md, docs/FORMATS.md). DS is the flat data
//     object, loaded at 0x80000 by the LX loader, so DS:xxxx = 0x80000 + xxxx.
//  3. Spawn-marker init callbacks, read from the marker table's bytes.
// Arg 0 (optional): path to reference/seabrook-quarantine.
//@category Quarantine
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.*;
import ghidra.program.model.symbol.SourceType;
import java.io.File;
import java.nio.file.*;
import java.util.*;
import java.util.regex.*;

public class ApplyQuarantineLabels extends GhidraScript {
    static final long DS = 0x80000;
    static final Pattern INSN = Pattern.compile("%%insn_([0-9a-f]{8})_");

    @Override
    public void run() throws Exception {
        String[] a = getScriptArgs();
        File sb = a.length > 0 ? new File(a[0])
            : new File(getSourceFile().getParentFile().getParentFile().getParentFile().getAbsolutePath(), "reference/seabrook-quarantine");
        File funcs = new File(sb, "disassembly/SKIPIT/src/functions");
        if (funcs.isDirectory()) seabrook(funcs.toPath()); else printerr("Seabrook disassembly not found at " + funcs + "; skipping its names");
        dataLabels();
        markerCallbacks();
    }

    void seabrook(Path root) throws Exception {
        int n = 0;
        List<Path> files = new ArrayList<>();
        try (var s = Files.walk(root)) { s.filter(p -> p.toString().endsWith(".asm")).forEach(files::add); }
        for (Path p : files) {
            if (root.relativize(p).startsWith("unresolved")) continue;
            String name = p.getFileName().toString().replace(".asm", "");
            Matcher m = INSN.matcher(Files.readString(p));
            if (!m.find()) continue;
            nameFunction(toAddr(Long.parseLong(m.group(1), 16)), name, "Seabrook: " + root.getParent().getParent().relativize(p).toString().replace('\\', '/'));
            n++;
        }
        println("Seabrook function names applied: " + n);
    }

    void nameFunction(Address at, String name, String comment) throws Exception {
        Function f = getFunctionAt(at);
        if (f == null) { disassemble(at); f = createFunction(at, name); }
        if (f == null) { printerr("could not create function " + name + " at " + at); return; }
        f.setName(name, SourceType.IMPORTED);
        if (comment != null) f.setComment(comment);
    }

    void label(long ds, String name, String comment) throws Exception {
        Address at = toAddr(DS + ds);
        createLabel(at, name, true, SourceType.USER_DEFINED);
        if (comment != null) setPlateComment(at, comment);
    }

    void dataLabels() throws Exception {
        label(0x5D64, "marker_spawn_table", "64 x 12 bytes, indexed by MAP marker (cell bits 10-15): u32 init callback, i16 lane selector, two radii (docs/TRAFFIC.md)");
        label(0x6064, "ahead_cell_offsets", "heading-dependent cell offsets ahead of the cab (docs/TRAFFIC.md)");
        label(0x60B4, "ahead_cell_columns", null);
        label(0x60E8, "wall_gun_block_lists", "per-district block IDs that get a wall gun (docs/TRAFFIC.md)");
        label(0x614C, "lane_offset_table", "lane x/y per COLLDAT class: 156 or 356 (docs/TRAFFIC.md)");
        label(0xFC28, "actor_pool", "124-byte actor records (docs/TRAFFIC.md)");
        label(0x64E8, "district_wall_bank_names", "64 bytes per district (docs/FORMATS.md)");
        label(0x6680, "district_floor_names", null);
        label(0x6698, "district_sky_names", null);
        label(0x66B0, "district_map_names", null);
        label(0xABA8, "map_to_blk_table", "id-1 for all 128 IDs (docs/FORMATS.md)");
        label(0xADAC, "district_blk_names", null);
        label(0xADC4, "district_bsp_names", null);
        label(0xC7DC, "district_display_names", null);
        label(0xA9BA, "view_cell_offsets", "7x7 neighbourhood offsets around the camera (docs/RESEARCH.md)");
        label(0x2EA8, "fmt_boda", "\"boda%d\"");
        label(0x27270, "blk_runtime_descriptors", "40-byte runtime BLK descriptors");
        label(0x29150, "sassy_version_flag", null);
        nameFunction(toAddr(0x4C758), "marker_init_mine", "init callback for markers 1-3. docs/TRAFFIC.md says 0x3C758: that is the raw pre-fixup value in the file");
    }

    // Names every distinct init callback after the markers that use it, e.g. marker_init_m04_m06.
    void markerCallbacks() throws Exception {
        Map<Long, List<Integer>> byCb = new TreeMap<>();
        for (int i = 1; i < 64; i++) {
            long cb = getInt(toAddr(DS + 0x5D64 + 12L * i)) & 0xFFFFFFFFL;
            if (cb != 0) byCb.computeIfAbsent(cb, k -> new ArrayList<>()).add(i);
        }
        // Self-check: the file holds 0x3C758 (docs/TRAFFIC.md); the LE fixup makes it 0x10000 + 0x3C758.
        if (getInt(toAddr(DS + 0x5D64 + 12)) != 0x4C758) printerr("marker 1 callback is not 0x4C758: DS base or fixups are wrong");
        for (var e : byCb.entrySet()) {
            List<Integer> m = e.getValue();
            Address at = toAddr(e.getKey());
            Function f = getFunctionAt(at);
            String desc = "init callback for markers " + m;
            if (f != null && f.getSymbol().getSource() != SourceType.DEFAULT) { // already named (Seabrook or mine)
                String c = f.getComment() == null ? "" : f.getComment();
                if (!c.contains(desc)) f.setComment(c.isEmpty() ? desc : c + "\n" + desc);
                continue;
            }
            String name = String.format("marker_init_m%02d", m.get(0)) + (m.size() > 1 ? String.format("_m%02d", m.get(m.size() - 1)) : "");
            nameFunction(at, name, desc);
        }
        println("marker callbacks: " + byCb.size());
    }
}
