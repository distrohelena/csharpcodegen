import { ArgumentNullException } from "./argument-null.exception";

/** URI data decoding compatible with System.Uri, without applying form-url-encoding rules. */
export class Uri {
    /** Decodes percent-escaped valid UTF-8 once, preserving malformed escapes and invalid UTF-8 bytes exactly. */
    static UnescapeDataString(stringToUnescape: string): string {
        if (stringToUnescape == null) throw new ArgumentNullException("stringToUnescape");
        let result = '';
        for (let index = 0; index < stringToUnescape.length;) {
            const first = Uri.escapedByte(stringToUnescape, index);
            if (first < 0) {
                result += stringToUnescape[index];
                index += 1;
                continue;
            } else if (first < 0x80) {
                result += String.fromCharCode(first);
                index += 3;
                continue;
            }
            const count = first >= 0xc2 && first <= 0xdf ? 2
                : first >= 0xe0 && first <= 0xef ? 3
                : first >= 0xf0 && first <= 0xf4 ? 4 : 0;
            let scalar = first & (count === 2 ? 0x1f : count === 3 ? 0x0f : 0x07);
            let valid = count !== 0;
            for (let offset = 1; valid && offset < count; offset += 1) {
                const next = Uri.escapedByte(stringToUnescape, index + offset * 3);
                if (next < 0x80 || next > 0xbf
                    || offset === 1 && (first === 0xe0 && next < 0xa0 || first === 0xed && next > 0x9f
                        || first === 0xf0 && next < 0x90 || first === 0xf4 && next > 0x8f)) {
                    valid = false;
                } else scalar = (scalar << 6) | (next & 0x3f);
            }
            if (valid) {
                result += String.fromCodePoint(scalar);
                index += count * 3;
            } else {
                // Preserve this byte's original hex case, then let the next escape begin a fresh UTF-8 scalar.
                result += stringToUnescape.slice(index, index + 3);
                index += 3;
            }
        }
        return result;
    }

    /** Reads exactly one percent triplet; malformed or absent escapes are returned as the invalid-byte sentinel. */
    private static escapedByte(value: string, index: number): number {
        if (index + 2 >= value.length || value[index] !== '%') return -1;
        const high = Uri.hexDigit(value.charCodeAt(index + 1));
        const low = Uri.hexDigit(value.charCodeAt(index + 2));
        return high < 0 || low < 0 ? -1 : (high << 4) | low;
    }

    /** Accepts only ASCII hexadecimal digits, preserving all other UTF-16 units as literal input. */
    private static hexDigit(code: number): number {
        if (code >= 48 && code <= 57) return code - 48;
        else if (code >= 65 && code <= 70) return code - 55;
        else if (code >= 97 && code <= 102) return code - 87;
        return -1;
    }
}
