'use strict';

const { mask, parenBack, bindNames, lineIndexer } = require('./definitions');

const IDENT_START = /[\p{L}_]/u;
const IDENT_PART = /[\p{L}\p{N}_]/u;
const SELF_NAMES = new Set(['self', 'this', 'instance']);

function nameBefore(text, at) {
    let j = at - 1;
    while (j >= 0 && (text[j] === ' ' || text[j] === '\t')) j--;
    if (j < 0 || !IDENT_PART.test(text[j])) return null;
    const end = j + 1;
    while (j >= 0 && IDENT_PART.test(text[j])) j--;
    const start = j + 1;
    if (!IDENT_START.test(text[start])) return null;
    if (start > 0 && text[start - 1] === '.') return null;
    return { name: text.slice(start, end), start };
}

function matchingBrace(text, open) {
    let depth = 0;
    for (let i = open; i < text.length; i++) {
        if (text[i] === '{') depth++;
        else if (text[i] === '}') {
            depth--;
            if (depth === 0) return i;
        }
    }
    return -1;
}

function expressionEnd(text, from) {
    let depth = 0;
    for (let i = from; i < text.length; i++) {
        const c = text[i];
        if (c === '(' || c === '[' || c === '{') depth++;
        else if (c === ')' || c === ']' || c === '}') {
            if (depth === 0) return i;
            depth--;
        } else if (depth === 0 && (c === ';' || c === '\n')) {
            return i;
        }
    }
    return text.length;
}

function lambdas(text) {
    const out = [];
    for (const m of text.matchAll(/=>/g)) {
        const arrow = m.index;
        let names = [];
        let k = arrow - 1;
        while (k >= 0 && (text[k] === ' ' || text[k] === '\t')) k--;
        if (k >= 0 && text[k] === ')') {
            const p = parenBack(text, k);
            if (p) {
                const bound = [];
                bindNames(p.inner, p.start, bound, 'param');
                names = bound.map((b) => b.name);
            }
        } else {
            const head = nameBefore(text, arrow);
            if (head) names = [head.name];
        }
        names = names.filter((n) => n !== '_' && !SELF_NAMES.has(n));
        if (names.length === 0) continue;
        let start = arrow + 2;
        while (start < text.length && /\s/.test(text[start])) start++;
        let end;
        if (text[start] === '{') {
            const close = matchingBrace(text, start);
            end = close < 0 ? text.length : close + 1;
        } else {
            end = expressionEnd(text, start);
        }
        out.push({ start, end, names });
    }
    return out;
}

function parameterTokens(source) {
    const text = mask(source);
    const list = lambdas(text);
    const toLine = lineIndexer(source);
    const out = [];
    for (let i = 0; i < text.length;) {
        if (!IDENT_START.test(text[i]) || (i > 0 && IDENT_PART.test(text[i - 1]))) {
            i++;
            continue;
        }
        let j = i + 1;
        while (j < text.length && IDENT_PART.test(text[j])) j++;
        const name = text.slice(i, j);
        let isParam = false;
        for (const lam of list) {
            if (i >= lam.start && i < lam.end && lam.names.includes(name)) {
                isParam = true;
                break;
            }
        }
        if (isParam && !(i > 0 && text[i - 1] === '.')) {
            const pos = toLine(i);
            out.push({ line: pos.line, character: pos.character, length: j - i });
        }
        i = j;
    }
    return out;
}

module.exports = { parameterTokens };
