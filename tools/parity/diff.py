#!/usr/bin/env python3
"""Compare two day dumps of the parity probe (Node first, C# second) and print the first differing JSON paths."""
import json, sys

def load(path):
    state, events, count = open(path, encoding='utf-8').read().rstrip('\n').split('\n')
    return {'state': json.loads(state), 'events': json.loads(events), 'count': int(count)}

out = []
def walk(a, b, path):
    if len(out) >= int(sys.argv[3]) if len(sys.argv) > 3 else len(out) >= 25: return
    if type(a) != type(b) and not (isinstance(a, (int, float)) and isinstance(b, (int, float))):
        out.append(f'{path}: node {short(a)} | c# {short(b)}'); return
    if isinstance(a, dict):
        for k in sorted(set(a) | set(b)):
            if k not in a: out.append(f'{path}.{k}: missing in node | c# {short(b[k])}')
            elif k not in b: out.append(f'{path}.{k}: node {short(a[k])} | missing in c#')
            else: walk(a[k], b[k], f'{path}.{k}')
        if list(a) != list(b) and set(a) == set(b): out.append(f'{path}: key order node {list(a)} | c# {list(b)}')
    elif isinstance(a, list):
        if len(a) != len(b): out.append(f'{path}: length node {len(a)} | c# {len(b)}')
        for i, (x, y) in enumerate(zip(a, b)): walk(x, y, f'{path}[{i}]')
    elif a != b and not (a != a and b != b):
        out.append(f'{path}: node {short(a)} | c# {short(b)}')

def short(v):
    s = json.dumps(v)
    return s if len(s) < 160 else s[:157] + '...'

walk(load(sys.argv[1]), load(sys.argv[2]), '$')
print('\n'.join(out) if out else 'identical')
