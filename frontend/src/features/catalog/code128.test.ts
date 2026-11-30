import { expect, test } from 'vitest'
import { code128Label } from './code128'

test('Code 128 B renders the start B, A, checksum 34, stop, and ten-module quiet zones', () => {
  const label = code128Label('A')
  expect(label).toContain('viewBox="0 0 66 80"')
  expect([...label.matchAll(/<rect x="(\d+)" y="4" width="(\d+)"/g)].map(match => [Number(match[1]), Number(match[2])])).toEqual([
    [10, 2], [13, 1], [16, 1], [21, 1], [23, 1], [27, 2], [32, 1], [36, 1], [38, 2],
    [43, 2], [48, 3], [52, 1], [54, 2],
  ])
  expect(code128Label('00<&>')).toContain('00&lt;&amp;&gt;')
  expect(() => code128Label('AB\n')).toThrow()
})
