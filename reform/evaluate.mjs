import { evaluateDan } from "../vendor/reform/dan_rank.js";
import { makeControlPointAccessors, toDanNotes } from "../vendor/reform/dan_bridge.js";
import { parseOsu } from "../vendor/reform/osu_parser.js";

export function evaluateJson(json) {
    const { osu, rate, od, hits } = JSON.parse(json);
    if (!Number.isFinite(rate) || rate <= 0) {
        throw new RangeError("Reform requires a positive, constant clock rate");
    }

    const beatmap = parseOsu(osu);
    const { beatLengthAt, svAt } = makeControlPointAccessors(beatmap);
    const sourceNotes = (hits ?? toDanNotes(beatmap)).slice().sort((a, b) => a.time - b.time);
    if (sourceNotes.length === 0)
        return "null";

    const notes = rate === 1 ? sourceNotes : sourceNotes.map(note => ({ ...note, time: note.time / rate }));
    const { dan, grade, keytype, nps } = evaluateDan({
        notes,
        beatLengthAt: time => beatLengthAt(time * rate) / rate,
        svAt: time => svAt(time * rate),
        od: od ?? beatmap.od,
    });
    return JSON.stringify({ dan, grade, keytype, nps });
}
