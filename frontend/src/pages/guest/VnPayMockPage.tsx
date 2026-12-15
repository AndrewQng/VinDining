import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { CreditCard, QrCode, ShieldCheck } from 'lucide-react'
import QRCode from 'qrcode'
import { Button, Card, Input, Money, PageHeader, Skeleton } from '@/components/ui'
import { useDocumentTitle } from '@/hooks/useDocumentTitle'
import { cn } from '@/lib/utils'
import { buildVietQrPayload, DEFAULT_VIETQR_MERCHANT } from '@/lib/vietqr'
import { reservationApi } from '@/services/api'
import type { ApiErrorResponse, DepositPaymentMethod } from '@/types'
import { loadBookingDraft, saveBookingDraft } from './bookingState'

/** Simulated VNPAY deposit payment page calling POST /api/payments/vnpay-ipn. */
export function VnPayMockPage() {
  useDocumentTitle('Cổng thanh toán VNPAY')
  const { code = '' } = useParams<{ code: string }>()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const draft = loadBookingDraft()
  const hasMatchingDraft = draft.holdReservation?.bookingCode === code
  const [method, setMethod] = useState<DepositPaymentMethod>('VietQR')
  const [phoneNumber, setPhoneNumber] = useState(
    hasMatchingDraft ? draft.phoneNumber : ''
  )
  const [ownerPhone, setOwnerPhone] = useState(
    hasMatchingDraft ? draft.phoneNumber.trim() : ''
  )
  const [phoneError, setPhoneError] = useState<string | null>(null)
  const [errorMessage, setErrorMessage] = useState<string | null>(null)
  const [qrDataUrl, setQrDataUrl] = useState<string | null>(null)

  const {
    data: reservation,
    isLoading,
    isError,
  } = useQuery({
    queryKey: ['pending-reservation', code, ownerPhone],
    queryFn: () => reservationApi.getByCode(code, ownerPhone),
    enabled: Boolean(code) && Boolean(ownerPhone),
    retry: false,
  })

  const handlePhoneSubmit = (event: FormEvent) => {
    event.preventDefault()
    const normalized = phoneNumber.trim()
    if (!normalized) {
      setPhoneError('Vui lòng nhập số điện thoại đã đăng ký')
      return
    }
    setPhoneError(null)
    setOwnerPhone(normalized)
  }

  const ipnMutation = useMutation({
    mutationFn: () =>
      reservationApi.processVnPayIpn({
        bookingCode: code,
        phoneNumber: ownerPhone,
        transactionId: `VNP-${code}-${Date.now()}`,
        paymentMethod: method,
        responseCode: '00',
      }),
    onSuccess: (res) => {
      void queryClient.invalidateQueries({ queryKey: ['booking-slots'] })
      void queryClient.invalidateQueries({ queryKey: ['booking-all-slots'] })
      const current = loadBookingDraft()
      if (!res.success || res.reservation?.status !== 'Reserved') {
        saveBookingDraft({ ...current, step: 'expired', holdReservation: null })
        navigate('/dat-ban', { replace: true })
        return
      }
      saveBookingDraft({
        ...current,
        step: 'confirmed',
        holdReservation: null,
        confirmedReservation: res.reservation,
      })
      navigate(`/dat-ban?confirmed=${encodeURIComponent(code)}`, {
        replace: true,
      })
    },
    onError: (err) => {
      if (isAxiosError<ApiErrorResponse>(err)) {
        if (err.response?.status === 410) {
          const current = loadBookingDraft()
          saveBookingDraft({ ...current, step: 'expired' })
          navigate('/dat-ban', { replace: true })
          return
        }
        setErrorMessage(
          err.response?.data?.message ?? 'Thanh toán không thành công'
        )
      } else {
        setErrorMessage('Không thể kết nối cổng thanh toán')
      }
    },
  })

  const cancelHoldMutation = useMutation({
    mutationFn: () =>
      reservationApi.processVnPayIpn({
        bookingCode: code,
        phoneNumber: ownerPhone,
        transactionId: `VNP-CANCEL-${code}-${Date.now()}`,
        paymentMethod: method,
        responseCode: '24',
      }),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: ['booking-slots'] })
      void queryClient.invalidateQueries({ queryKey: ['booking-all-slots'] })
      const current = loadBookingDraft()
      saveBookingDraft({ ...current, step: 'table', holdReservation: null })
      navigate('/dat-ban', { replace: true })
    },
  })

  const depositAmount = reservation?.deposit?.amount ?? 0
  const vietQrPayload = useMemo(() => {
    if (!reservation) return ''
    return buildVietQrPayload({
      bankBin: DEFAULT_VIETQR_MERCHANT.bankBin,
      accountNumber: DEFAULT_VIETQR_MERCHANT.accountNumber,
      amount: depositAmount,
      description: reservation.bookingCode,
    })
  }, [reservation, depositAmount])

  useEffect(() => {
    if (method !== 'VietQR' || !vietQrPayload) {
      setQrDataUrl(null)
      return
    }
    let cancelled = false
    void QRCode.toDataURL(vietQrPayload, {
      width: 220,
      margin: 2,
      errorCorrectionLevel: 'M',
    })
      .then((url) => {
        if (!cancelled) setQrDataUrl(url)
      })
      .catch(() => {
        if (!cancelled) setQrDataUrl(null)
      })
    return () => {
      cancelled = true
    }
  }, [method, vietQrPayload])

  if (!ownerPhone || (isError && !reservation)) {
    return (
      <div className="max-w-lg mx-auto px-4 py-10 space-y-6">
        <PageHeader title="Cổng thanh toán VNPAY (mô phỏng)" backTo="/dat-ban" />
        <Card className="space-y-4">
          <p className="text-sm text-ink-muted">
            Nhập số điện thoại đã đăng ký cho mã giữ chỗ để tiếp tục thanh toán.
          </p>
          <form onSubmit={handlePhoneSubmit} className="space-y-4">
            <Input
              label="Số điện thoại *"
              type="tel"
              value={phoneNumber}
              onChange={(event) => setPhoneNumber(event.target.value)}
              placeholder="0901 234 567"
              error={phoneError ?? undefined}
            />
            {isError && (
              <p role="alert" className="text-sm text-danger">
                Không tìm thấy phiên giữ chỗ khớp với mã và số điện thoại này.
              </p>
            )}
            <Button type="submit" loading={isLoading} fullWidth>
              Tra cứu phiên giữ chỗ
            </Button>
          </form>
        </Card>
      </div>
    )
  }

  if (isLoading) {
    return (
      <div className="max-w-lg mx-auto px-4 py-10 space-y-4">
        <Skeleton className="h-10 w-64" />
        <Skeleton className="h-80 w-full" />
      </div>
    )
  }

  if (isError || !reservation) {
    return (
      <div className="max-w-lg mx-auto px-4 py-10 space-y-6">
        <PageHeader
          title="Cổng thanh toán VNPAY (mô phỏng)"
          backTo="/dat-ban"
        />
        <Card className="space-y-4 text-center py-8">
          <p className="text-sm text-ink-muted">
            Phiên giữ chỗ không tồn tại hoặc đã hết hạn 17 phút.
          </p>
          <Button onClick={() => navigate('/dat-ban')}>
            Quay lại đặt bàn
          </Button>
        </Card>
      </div>
    )
  }

  const amount = reservation.deposit?.amount ?? 0

  return (
    <div className="max-w-lg mx-auto px-4 py-10 space-y-6">
      <PageHeader
        title="Cổng thanh toán VNPAY (mô phỏng)"
        backTo="/dat-ban"
        backLabel="Hủy giao dịch"
      />

      <Card className="space-y-6">
        <div className="flex items-center justify-between gap-2 px-3 py-2 rounded-lg bg-card border border-line text-xs text-ink-muted">
          <span className="inline-flex items-center gap-1.5 text-accent font-medium">
            <ShieldCheck className="w-4 h-4" aria-hidden="true" />
            Thanh toán đặt cọc
          </span>
          <span>Mã: {reservation.bookingCode}</span>
        </div>

        <div className="grid grid-cols-2 gap-3" role="radiogroup" aria-label="Phương thức thanh toán">
          <button
            type="button"
            role="radio"
            aria-checked={method === 'VietQR'}
            onClick={() => setMethod('VietQR')}
            className={cn(
              'p-3.5 rounded-xl border text-left transition-colors space-y-1 cursor-pointer',
              method === 'VietQR'
                ? 'border-primary ring-1 ring-primary bg-card text-accent'
                : 'border-line bg-card text-ink-muted hover:text-ink'
            )}
          >
            <QrCode className="w-5 h-5" aria-hidden="true" />
            <p className="text-sm font-medium text-ink">VietQR</p>
            <p className="text-xs text-ink-muted">Quét mã để cọc</p>
          </button>

          <button
            type="button"
            role="radio"
            aria-checked={method === 'Card'}
            onClick={() => setMethod('Card')}
            className={cn(
              'p-3.5 rounded-xl border text-left transition-colors space-y-1 cursor-pointer',
              method === 'Card'
                ? 'border-primary ring-1 ring-primary bg-card text-accent'
                : 'border-line bg-card text-ink-muted hover:text-ink'
            )}
          >
            <CreditCard className="w-5 h-5" aria-hidden="true" />
            <p className="text-sm font-medium text-ink">Thẻ ngân hàng</p>
            <p className="text-xs text-ink-muted">Thẻ nội địa / quốc tế</p>
          </button>
        </div>

        {method === 'VietQR' ? (
          <div className="p-5 rounded-xl bg-card border border-line flex flex-col items-center gap-3 text-center">
            {qrDataUrl ? (
              <div className="p-2.5 rounded-xl bg-white shadow-sm">
                <img
                  src={qrDataUrl}
                  alt={`Mã VietQR đặt cọc ${reservation.bookingCode}`}
                  className="w-48 h-48 block"
                />
              </div>
            ) : (
              <div className="w-48 h-48 rounded-xl border-2 border-dashed border-primary/60 flex flex-col items-center justify-center gap-1 bg-surface">
                <QrCode className="w-16 h-16 text-accent" aria-hidden="true" />
                <span className="text-[11px] font-medium text-ink-muted">
                  {reservation.bookingCode}
                </span>
              </div>
            )}
            <div className="text-xs text-ink-muted space-y-0.5">
              <p className="font-medium text-ink">
                {DEFAULT_VIETQR_MERCHANT.bankName} ·{' '}
                {DEFAULT_VIETQR_MERCHANT.accountNumber}
              </p>
              <p>{DEFAULT_VIETQR_MERCHANT.accountName}</p>
              <p>
                Nội dung CK:{' '}
                <span className="font-mono text-accent">
                  {reservation.bookingCode}
                </span>
              </p>
            </div>
          </div>
        ) : (
          <div className="p-4 rounded-xl bg-card border border-line text-xs text-ink-muted space-y-1">
            <p className="font-medium text-ink">Thẻ ngân hàng mô phỏng</p>
            <p>Nhấn xác nhận để mô phỏng giao dịch thẻ thành công.</p>
          </div>
        )}

        <div className="text-center space-y-1">
          <p className="text-sm text-ink-muted">
            Đơn hàng: Đặt cọc bàn {reservation.tableNumber} · Mã{' '}
            {reservation.bookingCode}
          </p>
          <p className="text-xl font-semibold">
            Số tiền: <Money amount={amount} tone="accent" />
          </p>
        </div>

        {errorMessage && (
          <p role="alert" className="text-sm text-danger text-center">
            {errorMessage}
          </p>
        )}

        <div className="flex flex-col-reverse sm:flex-row gap-3">
          <Button
            variant="secondary"
            fullWidth
            loading={cancelHoldMutation.isPending}
            onClick={() => cancelHoldMutation.mutate()}
          >
            Hủy giao dịch
          </Button>
          <Button
            fullWidth
            loading={ipnMutation.isPending}
            onClick={() => ipnMutation.mutate()}
          >
            Xác nhận thanh toán
          </Button>
        </div>
      </Card>
    </div>
  )
}
