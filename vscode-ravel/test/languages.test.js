'use strict';

// 语言关联的用例(不依赖 vscode):
//     node vscode-ravel/test/languages.test.js
// 盯住 .rava 走 Ravel、.ravb 走字节码语法，并且引用的语法文件真能读出来。

const fs = require('fs');
const path = require('path');

let failed = 0;
let passed = 0;

function check(name, cond, detail) {
    if (cond) {
        passed++;
        console.log(`  ok   ${name}`);
    } else {
        failed++;
        console.log(`  FAIL ${name}${detail ? '\n       ' + detail : ''}`);
    }
}

const root = path.join(__dirname, '..');
const pkg = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
const langs = pkg.contributes.languages;
const grammars = pkg.contributes.grammars;

const ravel = langs.find((l) => l.id === 'ravel');
check('rav 走 Ravel', ravel && ravel.extensions.includes('.rav'));
check('rava 走 Ravel', ravel && ravel.extensions.includes('.rava'));

const ravb = langs.find((l) => l.id === 'ravb');
check('ravb 语言存在', !!ravb);
check('ravb 扩展名', ravb && ravb.extensions.includes('.ravb'));
check('ravb 语言配置存在', !!(ravb && fs.existsSync(path.join(root, ravb.configuration))));

for (const g of grammars) {
    check(`语法文件可读：${g.path}`, fs.existsSync(path.join(root, g.path)));
}
const ravbGrammar = grammars.find((g) => g.language === 'ravb');
check('ravb 语法已注册', !!ravbGrammar);
check('ravb scopeName', ravbGrammar && ravbGrammar.scopeName === 'source.ravb');

const raw = fs.readFileSync(path.join(root, ravbGrammar.path), 'utf8');
check('ravb 语法是合法 JSON', (() => { try { JSON.parse(raw); return true; } catch { return false; } })());

function stringCaptures(obj, out = [], path = '') {
    if (Array.isArray(obj)) {
        obj.forEach((v, i) => stringCaptures(v, out, `${path}[${i}]`));
    } else if (obj && typeof obj === 'object') {
        for (const [k, v] of Object.entries(obj)) {
            if (k === 'captures' && v && typeof v === 'object' && !Array.isArray(v)) {
                for (const [ck, cv] of Object.entries(v)) {
                    if (typeof cv === 'string') out.push(`${path}.captures.${ck}`);
                    else stringCaptures(cv, out, `${path}.captures.${ck}`);
                }
            } else {
                stringCaptures(v, out, `${path}.${k}`);
            }
        }
    }
    return out;
}

const ravelRaw = fs.readFileSync(path.join(root, 'syntaxes/ravel.tmLanguage.json'), 'utf8');
const ravelObj = JSON.parse(ravelRaw);
check('captures 全部为对象（ravel）', stringCaptures(ravelObj).length === 0, stringCaptures(ravelObj).join(', '));
check('captures 全部为对象（ravb）', stringCaptures(JSON.parse(raw)).length === 0, stringCaptures(JSON.parse(raw)).join(', '));

// 用几条真实 dump 形态核对 grammar 的正则能匹配
const dumpTitle = '──── C:/x/y.rav ────';
const heading = '---------------------------- 常量表 ----------------------------';
const instr = '  0  1:1    Load 1                      # 读取变量 print';
const row = '  0         1';
const rules = JSON.parse(raw).repository;
check('文件标题行', new RegExp(rules['file-title'].match, 'u').test(dumpTitle));
check('表头行', new RegExp(rules.heading.match, 'u').test(heading));
check('指令行', new RegExp(rules.instruction.match, 'u').test(instr));
check('表行', new RegExp(rules.row.match, 'u').test(row));

const ravelGrammar = JSON.parse(fs.readFileSync(path.join(root, 'syntaxes/ravel.tmLanguage.json'), 'utf8'));
const ravelNumber = ravelGrammar.repository.numbers.patterns[0];
check('Ravel 数字规则有 scope', ravelNumber.name === 'constant.numeric.ravel');
const numberRe = new RegExp(ravelNumber.match, 'u');
check('Ravel 数字 123', numberRe.test('123'));
check('Ravel 数字 2n', numberRe.test('2n'));
check('Ravel 数字 2.5f', numberRe.test('2.5f'));

const ravRules = ravelGrammar.repository;
const paramBegin = new RegExp(ravRules['lambda-parameters'].patterns[0].begin, 'u');
check('lambda 参数表 start', paramBegin.test('(x: int y: int) => {'));
check('lambda 参数表不是表达式', !paramBegin.test('(1 + 2)'));
const typedParam = new RegExp(ravRules['lambda-parameters'].patterns[0].patterns[1].match, 'u');
check('带类型参数名', typedParam.test('x: int'));
const shorthand = new RegExp(ravRules['lambda-parameters'].patterns[1].match, 'u');
check('单参数简写', shorthand.test('x =>'));
const defType = new RegExp(ravRules.definitions.patterns[0].match, 'u');
check('类型定义名', defType.test('IEnumerable ::= interface IMonad'));
const defFunc = new RegExp(ravRules.definitions.patterns[1].match, 'u');
check('函数定义名', defFunc.test('double := (x) => {'));
check('函数定义不认普通定义', !defFunc.test('double := 1'));
const defFuncName = ravRules.definitions.patterns[1].captures['1'].name;
check('函数定义用紫色', defFuncName === 'entity.name.function.ravel');
const defValue = new RegExp(ravRules.definitions.patterns[2].match, 'u');
check('值定义名', defValue.test('double :='));
check('普通变量定义用白色', ravRules.definitions.patterns[2].captures['1'].name === 'variable.other.readwrite.ravel');
check('修饰符用 keyword.other', ravRules.modifiers.patterns[0].name === 'keyword.other.ravel');
const valueType = ravRules.support.patterns.find((p) => p.name === 'constant.language.ravel');
const valueTypeRe = valueType ? new RegExp(valueType.match, 'u') : null;
check('值类型用蓝色 scope', !!valueTypeRe && valueTypeRe.test('int') && valueTypeRe.test('string') && valueTypeRe.test('Range') && !valueTypeRe.test('System.Range') && !valueTypeRe.test('list'));
const containerType = ravRules.support.patterns.find((p) => p.name === 'support.type.ravel' && (p.match || '').includes('list|set'));
check('其他类型用绿色 scope', !!containerType && new RegExp(containerType.match, 'u').test('list') && new RegExp(containerType.match, 'u').test('Ravel'));
const callRule = ravRules.support.patterns.find((p) => {
    if (p.name !== 'entity.name.function.ravel') return false;
    try {
        const re = new RegExp(p.match, 'u');
        return re.test('again 0') && !re.test('x = 1');
    } catch { return false; }
});
const callRe = callRule ? new RegExp(callRule.match, 'u') : null;
check('函数调用名', !!callRe && callRe.test('again 0') && callRe.test('f x') && callRe.test('c ()') && callRe.test('print x'));
check('非调用名不亮紫', !!callRe && !callRe.test('x = 1') && !callRe.test('x + 1') && !callRe.test('x: int'));
const wordOp = ravRules.operators.patterns.find((p) => p.name === 'keyword.operator.wordlike.ravel' && new RegExp(p.match, 'u').test('and') && new RegExp(p.match, 'u').test('or'));
check('and/or 词运算符', !!wordOp && !new RegExp(wordOp.match, 'u').test('order'));
const fallback = ravRules.support.patterns[ravRules.support.patterns.length - 1];
check('兜底标识符', fallback.name === 'variable.other.readwrite.ravel' && new RegExp(fallback.match, 'u').test('block'));
const field = new RegExp(ravRules.properties.patterns[0].match, 'u');
check('字段声明名', field.test('internal x: int = 1'));
check('字段声明不认定义', !field.test('double := 1'));
for (const rule of ravRules.support.patterns) {
    check('support 正则可用', (() => { try { new RegExp(rule.match || 'x', 'u'); return true; } catch { return false; } })());
}



console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);
