// Code 128 symbol widths in value order. Set B encodes printable ASCII, including leading zeroes.
const patterns = [
  '212222', '222122', '222221', '121223', '121322', '131222', '122213', '122312', '132212', '221213',
  '221312', '231212', '112232', '122132', '122231', '113222', '123122', '123221', '223211', '221132',
  '221231', '213212', '223112', '312131', '311222', '321122', '321221', '312212', '322112', '322211',
  '212123', '212321', '232121', '111323', '131123', '131321', '112313', '132113', '132311', '211313',
  '231113', '231311', '112133', '112331', '132131', '113123', '113321', '133121', '313121', '211331',
  '231131', '213113', '213311', '213131', '311123', '311321', '331121', '312113', '312311', '332111',
  '314111', '221411', '431111', '111224', '111422', '121124', '121421', '141122', '141221', '112214',
  '112412', '122114', '122411', '142112', '142211', '241211', '221114', '413111', '241112', '134111',
  '111242', '121142', '121241', '114212', '124112', '124211', '411212', '421112', '421211', '212141',
  '214121', '412121', '111143', '111341', '131141', '114113', '114311', '411113', '411311', '113141',
  '114131', '311141', '411131', '211412', '211214', '211232', '2331112',
]

export function code128Label(code: string) {
  if (!/^[!-~]{1,80}$/.test(code) || code.endsWith('\n') || code.endsWith('\r'))
    throw new Error('Mã vạch không hợp lệ.')
  const values = Array.from(code, char => char.charCodeAt(0) - 32)
  const startB = 104
  const checksum = values.reduce((sum, value, index) => sum + value * (index + 1), startB) % 103
  let x = 10
  const bars = [startB, ...values, checksum, 106].flatMap(value => Array.from(patterns[value]!, (width, index) => {
    const bar = index % 2 === 0 ? '<rect x="' + x + '" y="4" width="' + width + '" height="56"/>' : ''
    x += Number(width)
    return bar
  })).join('')
  const width = x + 10
  const text = code.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
  return '<svg xmlns="http://www.w3.org/2000/svg" width="' + (width * .33).toFixed(2) + 'mm" height="26.4mm" viewBox="0 0 ' +
    width + ' 80"><title>Mã vạch ' + text + '</title><rect width="100%" height="100%" fill="white"/>' +
    '<g fill="black" shape-rendering="crispEdges">' + bars + '</g><text x="' + width / 2 +
    '" y="74" text-anchor="middle" font-family="monospace" font-size="12" fill="black">' + text + '</text></svg>'
}
