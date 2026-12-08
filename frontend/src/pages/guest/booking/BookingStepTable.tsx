import { useLayoutEffect, useMemo, useRef, useState } from 'react'
import {
  BOOKING_TIMES,
  getSelectedTablesCapacity,
  MAX_MULTI_TABLES,
  suggestTableCombination,
  type SelectedTableItem,
} from '../bookingState'
import { GuestRoomPlan } from '@/components/floor-plan/GuestRoomPlan'
import {
  GUEST_AVAILABILITY_LABELS,
  layoutGuestRoom,
  ZONE_LANDMARKS,
  type RoomLayout,
} from '@/components/floor-plan/guestRoomLayout'
import { Button, Card, Skeleton } from '@/components/ui'
import { TABLE_ZONE_LABELS } from '@/domain'
import { cn } from '@/lib/utils'
import type { SlotTableDto, TableZone } from '@/types'
import {
  BOOKING_ZONES,
  canZoneAccommodateParty,
  countCombinableTables,
  countFreeTables,
  getZoneTables,
  useBookingAvailability,
} from './useBookingAvailability'
import { useStableViewportHeight } from './useStableViewportHeight'

/** Space kept under the plan inside the viewport: legend row + card padding. */
const BELOW_PLAN = 76
const MIN_PLAN_H = 240

export interface BookingStepTableProps {
  date: string
  time: string
  partySize: number
  zone: TableZone
  selectedTableId: string | null
  selectedTables: SelectedTableItem[]
  onSelectTable: (table: SlotTableDto) => void
  onSelectTables: (tables: SelectedTableItem[]) => void
  onChangeZone: (zone: TableZone) => void
  onChangeTime: (time: string) => void
}

/** G1.2 Chọn bàn: the zone's real floor plan, supporting both single and multi-table selection. */
export function BookingStepTable({
  date,
  time,
  partySize,
  zone,
  selectedTableId,
  selectedTables,
  onSelectTable,
  onSelectTables,
  onChangeZone,
  onChangeTime,
}: BookingStepTableProps) {
  const { data: slots, isError, refetch, isPlaceholderData } = useBookingAvailability(
    date,
    partySize
  )
  const viewportH = useStableViewportHeight()
  const planRef = useRef<HTMLDivElement>(null)
  const [frame, setFrame] = useState({ width: 0, top: 0 })
  const [manualMultiMode, setManualMultiMode] = useState(() => selectedTables.length > 1)
  const [limitMessage, setLimitMessage] = useState<string | null>(null)

  useLayoutEffect(() => {
    const el = planRef.current
    if (!el) return
    const measure = () => {
      const rect = el.getBoundingClientRect()
      const next = { width: Math.floor(el.clientWidth), top: Math.round(rect.top + window.scrollY) }
      setFrame((prev) => (prev.width === next.width && prev.top === next.top ? prev : next))
    }
    measure()
    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(measure)
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  const availH = Math.max(MIN_PLAN_H, viewportH - frame.top - BELOW_PLAN)

  const layouts = useMemo(() => {
    if (!slots || frame.width === 0) return null
    const byZone = {} as Record<TableZone, RoomLayout<SlotTableDto>>
    for (const z of BOOKING_ZONES) {
      byZone[z] = layoutGuestRoom(getZoneTables(slots, time, z), ZONE_LANDMARKS[z], frame.width, availH)
    }
    return byZone
  }, [slots, time, frame.width, availH])

  // One height for all zones, so switching zone never moves the legend or the page.
  const planH = layouts
    ? Math.ceil(Math.max(...BOOKING_ZONES.map((z) => layouts[z].height)))
    : Math.min(availH, 360)

  const layout = layouts?.[zone] ?? null
  const zoneTables = slots ? getZoneTables(slots, time, zone) : []
  const freeHere = slots ? countFreeTables(slots, time, zone) : 0
  const combinableHere = slots ? countCombinableTables(slots, time, zone) : 0
  const canAccommodateHere = slots ? canZoneAccommodateParty(slots, time, zone, partySize) : false
  const requiresMultiTable = freeHere === 0 && canAccommodateHere
  const isMultiMode = requiresMultiTable || manualMultiMode || selectedTables.length > 1
  const maxTablesAllowed = Math.min(MAX_MULTI_TABLES, Math.max(1, partySize))
  const selectedCapacity = getSelectedTablesCapacity(selectedTables)
  const seatsRemaining = Math.max(0, partySize - selectedCapacity)

  const otherTimes = slots
    ? BOOKING_TIMES.filter((t) => t !== time)
        .map((t) => ({
          time: t,
          count: countFreeTables(slots, t, zone),
          canCombine: canZoneAccommodateParty(slots, t, zone, partySize),
        }))
        .filter((s) => s.count > 0 || s.canCombine)
    : []

  const handlePickTable = (table: SlotTableDto) => {
    setLimitMessage(null)
    if (!isMultiMode) {
      onSelectTable(table)
      return
    }
    const exists = selectedTables.some((t) => t.id === table.id)
    if (exists) {
      onSelectTables(selectedTables.filter((t) => t.id !== table.id))
      return
    }
    if (selectedTables.length >= maxTablesAllowed) {
      setLimitMessage(`Mỗi đơn trực tuyến chỉ chọn tối đa ${maxTablesAllowed} bàn.`)
      return
    }
    onSelectTables([
      ...selectedTables,
      { id: table.id, tableNumber: table.tableNumber, capacity: table.capacity },
    ])
  }

  const handleSuggestCombo = () => {
    setLimitMessage(null)
    const suggested = suggestTableCombination(zoneTables, partySize, maxTablesAllowed)
    if (suggested.length > 0) {
      onSelectTables(
        suggested.map((t) => ({
          id: t.id,
          tableNumber: t.tableNumber,
          capacity: t.capacity,
        }))
      )
    }
  }

  return (
    <Card className="bg-surface/95 backdrop-blur-md space-y-4" data-testid="booking-step-table">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div className="flex flex-wrap items-center gap-2.5">
          <h2 className="text-base font-semibold text-accent">Chọn bàn</h2>
          {combinableHere >= 2 && partySize >= 2 && !requiresMultiTable && (
            <button
              type="button"
              aria-pressed={isMultiMode}
              data-testid="toggle-multi-table"
              onClick={() => {
                setLimitMessage(null)
                if (isMultiMode) {
                  setManualMultiMode(false)
                  if (selectedTables.length > 1) {
                    onSelectTables([])
                  }
                } else {
                  setManualMultiMode(true)
                }
              }}
              className={cn(
                'rounded-full border px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer',
                isMultiMode
                  ? 'border-primary bg-primary/15 text-accent'
                  : 'border-line bg-card text-ink-muted hover:text-ink'
              )}
            >
              {isMultiMode ? 'Đang bật: Đặt nhiều bàn' : 'Đặt nhiều bàn / Ghép bàn'}
            </button>
          )}
        </div>
        <div
          role="group"
          aria-label="Khu vực"
          className="grid grid-cols-3 gap-1 rounded-lg border border-line bg-bg p-1 sm:w-[360px]"
        >
          {BOOKING_ZONES.map((z) => {
            const count = slots ? countFreeTables(slots, time, z) : null
            const canZoneFit = slots ? canZoneAccommodateParty(slots, time, z, partySize) : false
            const active = z === zone
            return (
              <button
                key={z}
                type="button"
                aria-pressed={active}
                onClick={() => {
                  setLimitMessage(null)
                  onChangeZone(z)
                }}
                data-testid={`table-zone-${z}`}
                className={cn(
                  'flex flex-col items-center justify-center rounded-md px-2 py-1.5 transition-colors duration-150 cursor-pointer',
                  active
                    ? 'bg-card text-ink ring-1 ring-primary'
                    : 'text-ink-muted hover:text-ink hover:bg-card-hover'
                )}
              >
                <span className="text-sm font-medium leading-5">{TABLE_ZONE_LABELS[z]}</span>
                <span className="text-[11px] leading-4 tabular-nums text-ink-muted">
                  {count === null
                    ? ' '
                    : count > 0
                      ? `${count} bàn trống`
                      : canZoneFit
                        ? 'Ghép bàn'
                        : 'Hết bàn'}
                </span>
              </button>
            )
          })}
        </div>
      </div>

      {isMultiMode && canAccommodateHere && (
        <div
          data-testid="multi-table-bar"
          className="flex flex-wrap items-center justify-between gap-2.5 rounded-xl border border-primary/40 bg-card/90 px-3.5 py-2.5 text-xs"
        >
          <div className="space-y-0.5">
            <p className="font-semibold text-ink">
              {selectedTables.length > 0
                ? `Đã chọn: ${selectedTables.map((t) => t.tableNumber).join(' + ')} · ${selectedCapacity}/${partySize} ghế`
                : `Chọn từ 1–${maxTablesAllowed} bàn trống cùng khu vực cho ${partySize} khách`}
            </p>
            <p className={cn(seatsRemaining === 0 && selectedTables.length > 0 ? 'text-success' : 'text-ink-muted')}>
              {limitMessage
                ? limitMessage
                : selectedTables.length === 0
                  ? requiresMultiTable
                    ? 'Khu vực này không có bàn đơn đủ chỗ — vui lòng ghép nhiều bàn.'
                    : 'Bạn có thể chạm nhiều bàn trên sơ đồ để gộp chung một mã đặt bàn.'
                  : seatsRemaining > 0
                    ? `Cần chọn thêm ít nhất ${seatsRemaining} ghế để đủ chỗ.`
                    : 'Đã đủ sức chứa cho đoàn — bạn có thể tiếp tục.'}
            </p>
          </div>
          <div className="flex items-center gap-2">
            <Button
              type="button"
              variant="secondary"
              size="sm"
              data-testid="suggest-combo-btn"
              onClick={handleSuggestCombo}
            >
              Gợi ý ghép bàn
            </Button>
            {selectedTables.length > 0 && (
              <Button
                type="button"
                variant="secondary"
                size="sm"
                onClick={() => {
                  setLimitMessage(null)
                  onSelectTables([])
                }}
              >
                Bỏ chọn
              </Button>
            )}
          </div>
        </div>
      )}

      <div
        ref={planRef}
        data-testid="guest-plan-frame"
        className={cn(
          'flex w-full items-center justify-center transition-opacity duration-150',
          isPlaceholderData && 'opacity-60'
        )}
        style={{ height: `${planH}px` }}
      >
        {isError ? (
          <div className="space-y-3 text-center">
            <p className="text-sm text-danger">Không tải được sơ đồ bàn.</p>
            <Button variant="secondary" size="sm" onClick={() => refetch()}>
              Thử lại
            </Button>
          </div>
        ) : layout ? (
          <GuestRoomPlan
            layout={layout}
            selectedId={selectedTableId}
            selectedIds={selectedTables.map((t) => t.id)}
            multiSelect={isMultiMode}
            onSelect={handlePickTable}
            ariaLabel={`Sơ đồ bàn ${TABLE_ZONE_LABELS[zone]}`}
          />
        ) : (
          <Skeleton className="h-full w-full rounded-xl" />
        )}
      </div>

      <div className="min-h-10 flex items-center">
        {slots && !canAccommodateHere ? (
          <div className="flex flex-wrap items-center gap-x-3 gap-y-2" role="status">
            <p className="text-sm text-ink">
              Hết bàn cho {partySize} khách lúc {time}.
            </p>
            {otherTimes.map((s) => (
              <Button
                key={s.time}
                variant="secondary"
                size="sm"
                onClick={() => onChangeTime(s.time)}
              >
                {s.time} · {s.count > 0 ? `${s.count} bàn` : 'Ghép bàn'}
              </Button>
            ))}
          </div>
        ) : (
          <ul
            aria-label="Chú thích"
            className="flex flex-wrap items-center gap-x-5 gap-y-2 text-xs text-ink-muted"
          >
            <LegendItem state="selected" label="Bàn bạn chọn" />
            <LegendItem
              state="available"
              label={isMultiMode ? 'Trống (chọn để ghép)' : GUEST_AVAILABILITY_LABELS.available}
            />
            <LegendItem state="taken" label={GUEST_AVAILABILITY_LABELS.taken} />
            {!isMultiMode && (
              <LegendItem state="tooSmall" label={GUEST_AVAILABILITY_LABELS.tooSmall} />
            )}
          </ul>
        )}
      </div>
    </Card>
  )
}

function LegendItem({
  state,
  label,
}: {
  state: 'selected' | 'available' | 'taken' | 'tooSmall'
  label: string
}) {
  const chair = cn(
    'absolute left-1/2 h-[3px] w-2.5 -translate-x-1/2 rounded-[1px]',
    state === 'selected' && 'bg-primary',
    state === 'available' && 'bg-success/80',
    state === 'tooSmall' && 'bg-line-strong/70',
    state === 'taken' && 'bg-line'
  )
  return (
    <li className="inline-flex items-center gap-2">
      <span aria-hidden="true" className="relative inline-block h-[18px] w-4">
        <span className={cn(chair, 'top-0')} />
        <span
          className={cn(
            'absolute inset-x-0 top-[5px] h-2 rounded-[2px]',
            state === 'selected' && 'border-2 border-primary bg-primary/15',
            state === 'available' && 'border border-line-strong bg-card',
            state === 'tooSmall' && 'border border-dashed border-line-strong',
            state === 'taken' && 'border border-line bg-surface table-hatch'
          )}
        />
        <span className={cn(chair, 'bottom-0')} />
      </span>
      {label}
    </li>
  )
}
