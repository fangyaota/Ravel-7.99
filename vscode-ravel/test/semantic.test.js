'use strict';

const test = require('node:test');
const assert = require('node:assert');
const { parameterTokens } = require('../semantic');

test('lambda 参数引用在函数体里上色', () => {
    const src = 'f := (x: int k: int) => {\n    x + k;\n}\n';
    const tokens = parameterTokens(src);
    assert.deepStrictEqual(tokens, [
        { line: 1, character: 4, length: 1 },
        { line: 1, character: 8, length: 1 },
    ]);
});

test('普通局部变量不染色', () => {
    const src = 'result = Bench.Bench 3 () => {\n    i := 0\n    while { i < 1000000; } { i++ }\n}\n';
    assert.deepStrictEqual(parameterTokens(src), []);
});

test('参数处于调用位置也优先用参数色', () => {
    const src = 'g := (c: function) => { c (); c; }\n';
    assert.deepStrictEqual(parameterTokens(src), [
        { line: 0, character: 24, length: 1 },
        { line: 0, character: 30, length: 1 },
    ]);
});

test('成员访问不染色', () => {
    const src = 'g := (x: int) => { obj.x; x; }\n';
    assert.deepStrictEqual(parameterTokens(src), [
        { line: 0, character: 26, length: 1 },
    ]);
});

test('单参数简写与嵌套 lambda', () => {
    const src = 'f := (a: int) => { (b: int) => { a + b; }; a; }\n';
    const tokens = parameterTokens(src);
    assert.deepStrictEqual(tokens.map((t) => t.character), [33, 37, 43]);
});

test('字符串与注释里的名字不算', () => {
    const src = 'g := (x: int) => { print "x"; # x\n x; }\n';
    assert.deepStrictEqual(parameterTokens(src), [
        { line: 1, character: 1, length: 1 },
    ]);
});
