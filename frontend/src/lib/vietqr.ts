/**
 * Offline VietQR (EMVCo / NAPAS 247) payload generator.
 * Implements TLV encoding and CRC-16/CCITT-FALSE checksum without external APIs.
 */

export const VIETQR_BANK_BINS = {
  MB: '970422',
  VCB: '970436',
  TCB: '970407',
  ICB: '970415',
  BIDV: '970418',
  ACB: '970416',
  VPB: '970432',
  TPB: '970423',
  VIB: '970441',
  SHB: '970443',
  AGRIBANK: '970405',
} as const

export interface VietQrPayloadOptions {
  /** 6-digit NAPAS bank BIN (e.g. "970422" for MBBank) or short code in VIETQR_BANK_BINS. */
  bankBin: string
  /** Beneficiary bank account number. */
  accountNumber: string
  /** Optional transaction amount in VND. When > 0, generates a dynamic QR (tag 01 = 12). */
  amount?: number
  /** Optional transfer memo / purpose (diacritics are stripped for bank compatibility). */
  description?: string
}

export interface VietQrMerchantConfig {
  bankBin: string
  bankName: string
  accountNumber: string
  accountName: string
}

export const DEFAULT_VIETQR_MERCHANT: VietQrMerchantConfig = {
  bankBin: import.meta.env.VITE_VIETQR_BANK_BIN || VIETQR_BANK_BINS.MB,
  bankName: import.meta.env.VITE_VIETQR_BANK_NAME || 'MBBank',
  accountNumber: import.meta.env.VITE_VIETQR_ACCOUNT_NUMBER || '0702043724',
  accountName: import.meta.env.VITE_VIETQR_ACCOUNT_NAME || 'NGUYEN MANH QUYEN',
}

function tlv(id: string, value: string): string {
  const len = value.length.toString().padStart(2, '0')
  return `${id}${len}${value}`
}

export function sanitizeVietQrText(input: string, maxLength = 50): string {
  return input
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd')
    .replace(/Đ/g, 'D')
    .replace(/[^a-zA-Z0-9 .\-_]/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
    .slice(0, maxLength)
}

/**
 * Computes CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF, no reflection, no final XOR).
 */
export function computeCrc16CcittFalse(input: string): string {
  let crc = 0xffff
  for (let i = 0; i < input.length; i++) {
    crc ^= (input.charCodeAt(i) & 0xff) << 8
    for (let bit = 0; bit < 8; bit++) {
      if ((crc & 0x8000) !== 0) {
        crc = ((crc << 1) ^ 0x1021) & 0xffff
      } else {
        crc = (crc << 1) & 0xffff
      }
    }
  }
  return crc.toString(16).toUpperCase().padStart(4, '0')
}

export function resolveBankBin(bankBinOrCode: string): string {
  const normalized = bankBinOrCode.trim().toUpperCase()
  if (normalized in VIETQR_BANK_BINS) {
    return VIETQR_BANK_BINS[normalized as keyof typeof VIETQR_BANK_BINS]
  }
  return normalized
}

/**
 * Builds an EMVCo / NAPAS 247 VietQR string scannable by all Vietnamese banking apps.
 */
export function buildVietQrPayload(options: VietQrPayloadOptions): string {
  const bin = resolveBankBin(options.bankBin)
  const accountNumber = options.accountNumber.trim()
  const roundedAmount =
    options.amount && options.amount > 0 ? Math.round(options.amount) : 0

  const beneficiary = tlv('00', bin) + tlv('01', accountNumber)
  const merchantAccountInfo =
    tlv('00', 'A000000727') + tlv('01', beneficiary) + tlv('02', 'QRIBFTTA')

  const parts: string[] = [
    tlv('00', '01'),
    tlv('01', roundedAmount > 0 ? '12' : '11'),
    tlv('38', merchantAccountInfo),
    tlv('53', '704'),
  ]

  if (roundedAmount > 0) {
    parts.push(tlv('54', roundedAmount.toString()))
  }

  parts.push(tlv('58', 'VN'))

  const cleanDesc = options.description
    ? sanitizeVietQrText(options.description)
    : ''
  if (cleanDesc) {
    parts.push(tlv('62', tlv('08', cleanDesc)))
  }

  const bodyWithoutCrc = `${parts.join('')}6304`
  const crc = computeCrc16CcittFalse(bodyWithoutCrc)
  return `${bodyWithoutCrc}${crc}`
}
