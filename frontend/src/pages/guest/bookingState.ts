import type {
  DepositPaymentMethod,
  ReservationDto,
  SlotTableDto,
  TableZone,
} from '@/types'

export const MAX_MULTI_TABLES = 4
export const MAX_PARTY_SIZE = 20

export interface SelectedTableItem {
  id: string
  tableNumber: string
  capacity: number
}

export type BookingStep =
  | 'time-zone'
  | 'table'
  | 'set-menu'
  | 'contact'
  | 'hold'
  | 'confirmed'
  | 'expired'

export const BOOKING_TIMES = [
  '18:00',
  '18:30',
  '19:00',
  '19:30',
  '20:00',
] as const

export interface BookingDraft {
  step: BookingStep
  date: string
  time: string
  partySize: number
  zone: TableZone
  tableId: string | null
  tableNumber: string | null
  tableCapacity: number | null
  selectedTables: SelectedTableItem[]
  preOrderedTastingMenuId: string | null
  fullName: string
  phoneNumber: string
  email: string
  note: string
  paymentMethod: DepositPaymentMethod
  holdReservation: ReservationDto | null
  confirmedReservation: ReservationDto | null
}

const DRAFT_STORAGE_KEY = 'vd-booking-draft'

/** Returns tomorrow's local YYYY-MM-DD date string so fresh reservations default >= 4h ahead. */
export function getDefaultBookingDate(now: Date = new Date()): string {
  const tomorrow = new Date(now.getTime() + 24 * 3_600_000)
  const y = tomorrow.getFullYear()
  const m = String(tomorrow.getMonth() + 1).padStart(2, '0')
  const d = String(tomorrow.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

export function createInitialBookingDraft(overrides?: {
  setId?: string | null
  zone?: TableZone | null
}): BookingDraft {
  return {
    step: 'time-zone',
    date: getDefaultBookingDate(),
    time: '19:00',
    partySize: 4,
    zone: overrides?.zone ?? 'MainHall',
    tableId: null,
    tableNumber: null,
    tableCapacity: null,
    selectedTables: [],
    preOrderedTastingMenuId: overrides?.setId ?? null,
    fullName: '',
    phoneNumber: '',
    email: '',
    note: '',
    paymentMethod: 'VietQR',
    holdReservation: null,
    confirmedReservation: null,
  }
}

export function loadBookingDraft(overrides?: {
  setId?: string | null
  zone?: TableZone | null
}): BookingDraft {
  try {
    const raw = sessionStorage.getItem(DRAFT_STORAGE_KEY)
    if (raw) {
      const parsed = JSON.parse(raw) as BookingDraft
      if (parsed && parsed.step) {
        const legacyTables: SelectedTableItem[] =
          Array.isArray(parsed.selectedTables) && parsed.selectedTables.length > 0
            ? parsed.selectedTables
            : parsed.tableId && parsed.tableNumber
              ? [
                  {
                    id: parsed.tableId,
                    tableNumber: parsed.tableNumber,
                    capacity: parsed.tableCapacity ?? 0,
                  },
                ]
              : []
        return {
          ...parsed,
          selectedTables: legacyTables,
          preOrderedTastingMenuId:
            overrides?.setId ?? parsed.preOrderedTastingMenuId,
          zone: overrides?.zone ?? parsed.zone,
        }
      }
    }
  } catch {
    // Ignore invalid storage
  }
  return createInitialBookingDraft(overrides)
}

export function saveBookingDraft(draft: BookingDraft): void {
  try {
    sessionStorage.setItem(DRAFT_STORAGE_KEY, JSON.stringify(draft))
  } catch {
    // Ignore storage errors
  }
}

export function clearBookingDraft(): void {
  try {
    sessionStorage.removeItem(DRAFT_STORAGE_KEY)
  } catch {
    // Ignore
  }
}

/** Pure step transition helpers for G1 booking flow. */
export function getPreviousBookingStep(step: BookingStep): BookingStep | null {
  if (step === 'table') return 'time-zone'
  if (step === 'set-menu') return 'table'
  if (step === 'contact') return 'set-menu'
  if (step === 'hold') return 'contact'
  return null
}

export function getSelectedTablesCapacity(tables: SelectedTableItem[]): number {
  return tables.reduce((sum, t) => sum + t.capacity, 0)
}

export function isTableSelectionValid(
  tables: SelectedTableItem[],
  partySize: number
): boolean {
  if (tables.length === 0) return false
  if (tables.length > Math.min(MAX_MULTI_TABLES, Math.max(1, partySize))) {
    return false
  }
  return getSelectedTablesCapacity(tables) >= partySize
}

/** Suggests an optimal table combination (fewest tables, least excess seats, closest proximity). */
export function suggestTableCombination(
  zoneTables: SlotTableDto[],
  partySize: number,
  maxTables: number = MAX_MULTI_TABLES
): SlotTableDto[] {
  const free = zoneTables.filter((t) => t.availability !== 'taken')
  if (free.length === 0 || partySize <= 0) return []

  const limit = Math.min(maxTables, partySize, free.length)

  // Prefer single table if one fits
  const singleFits = free
    .filter((t) => t.capacity >= partySize)
    .sort((a, b) => a.capacity - b.capacity || a.tableNumber.localeCompare(b.tableNumber))
  if (singleFits.length > 0) return [singleFits[0]]

  let bestCombo: SlotTableDto[] = []
  let bestScore: [number, number, number] = [Infinity, Infinity, Infinity]

  const distanceSpread = (combo: SlotTableDto[]) => {
    let total = 0
    for (let i = 0; i < combo.length; i++) {
      for (let j = i + 1; j < combo.length; j++) {
        total += Math.hypot(combo[i].posX - combo[j].posX, combo[i].posY - combo[j].posY)
      }
    }
    return total
  }

  const dfs = (startIdx: number, chosen: SlotTableDto[], capSum: number) => {
    if (capSum >= partySize) {
      const score: [number, number, number] = [
        chosen.length,
        capSum - partySize,
        distanceSpread(chosen),
      ]
      if (
        score[0] < bestScore[0] ||
        (score[0] === bestScore[0] && score[1] < bestScore[1]) ||
        (score[0] === bestScore[0] && score[1] === bestScore[1] && score[2] < bestScore[2])
      ) {
        bestScore = score
        bestCombo = [...chosen]
      }
      return
    }
    if (chosen.length >= limit) return
    if (chosen.length >= bestScore[0]) return

    for (let i = startIdx; i < free.length; i++) {
      chosen.push(free[i])
      dfs(i + 1, chosen, capSum + free[i].capacity)
      chosen.pop()
    }
  }

  dfs(0, [], 0)
  return bestCombo
}

export function canAdvanceFromStep(draft: BookingDraft): boolean {
  if (draft.step === 'time-zone') {
    return Boolean(draft.date && draft.time && draft.partySize >= 1)
  }
  if (draft.step === 'table') {
    const tables =
      draft.selectedTables.length > 0
        ? draft.selectedTables
        : draft.tableId
          ? [
              {
                id: draft.tableId,
                tableNumber: draft.tableNumber ?? '',
                capacity: draft.tableCapacity ?? draft.partySize,
              },
            ]
          : []
    return isTableSelectionValid(tables, draft.partySize)
  }
  if (draft.step === 'set-menu') {
    return true
  }
  if (draft.step === 'contact') {
    return Boolean(
      draft.fullName.trim() &&
        draft.phoneNumber.trim() &&
        draft.email.trim()
    )
  }
  return false
}

export function validateContactFields(input: {
  fullName: string
  phoneNumber: string
  email: string
}): Partial<Record<'fullName' | 'phoneNumber' | 'email', string>> {
  const errors: Partial<Record<'fullName' | 'phoneNumber' | 'email', string>> =
    {}
  if (input.fullName.trim().length < 2) {
    errors.fullName = 'Vui lòng nhập họ và tên'
  }
  const digits = input.phoneNumber.replace(/\D/g, '')
  if (digits.length < 9 || digits.length > 11) {
    errors.phoneNumber = 'Số điện thoại cần từ 9 đến 11 chữ số'
  }
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(input.email.trim())) {
    errors.email = 'Địa chỉ email chưa hợp lệ'
  }
  return errors
}

export function buildReservationIso(date: string, time: string): string {
  return new Date(`${date}T${time}:00`).toISOString()
}
