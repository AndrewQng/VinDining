import { describe, expect, it } from 'vitest'
import {
  buildVietQrPayload,
  computeCrc16CcittFalse,
  sanitizeVietQrText,
  VIETQR_BANK_BINS,
} from './vietqr'

describe('vietqr generator (EMVCo / NAPAS 247)', () => {
  it('computes CRC-16/CCITT-FALSE accurately on standard test vector', () => {
    expect(computeCrc16CcittFalse('123456789')).toBe('29B1')
  })

  it('strips Vietnamese diacritics and unsafe characters from memo', () => {
    expect(sanitizeVietQrText('Đặt cọc bàn VD-261215-ABC12!')).toBe(
      'Dat coc ban VD-261215-ABC12'
    )
  })

  it('builds a valid dynamic VietQR payload with amount, memo, and CRC', () => {
    const payload = buildVietQrPayload({
      bankBin: 'MB',
      accountNumber: '0702043724',
      amount: 500000,
      description: 'VD-261215-ABC12',
    })

    expect(payload.startsWith('000201010212')).toBe(true)
    expect(payload).toContain('A000000727')
    expect(payload).toContain(`0006${VIETQR_BANK_BINS.MB}01100702043724`)
    expect(payload).toContain('0208QRIBFTTA')
    expect(payload).toContain('5303704')
    expect(payload).toContain('5406500000')
    expect(payload).toContain('5802VN')
    expect(payload).toContain('0815VD-261215-ABC12')
    expect(payload).toMatch(/6304[0-9A-F]{4}$/)

    const body = payload.slice(0, -4)
    const crc = payload.slice(-4)
    expect(computeCrc16CcittFalse(body)).toBe(crc)
  })

  it('builds a static QR (010211) when amount is omitted or zero', () => {
    const payload = buildVietQrPayload({
      bankBin: VIETQR_BANK_BINS.MB,
      accountNumber: '0702043724',
    })

    expect(payload.startsWith('000201010211')).toBe(true)
    expect(payload).toContain('53037045802VN')
  })
})
