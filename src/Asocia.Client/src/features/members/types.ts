import type { components } from '@/api/schema'

// Alias cortos de los DTOs de la API de socios. El nombre del contrato
// (components['schemas'][...]) sigue siendo el del DTO de .NET.
export type MemberSummary = components['schemas']['MemberSummaryResponse']
export type MemberList = components['schemas']['MemberListResponse']
export type MemberDetails = components['schemas']['MemberDetailsResponse']
export type MemberHistory = components['schemas']['MemberHistoryResponse']
export type MemberHistoryEntry = components['schemas']['MemberHistoryEntryResponse']
export type MemberHistoryKind = MemberHistoryEntry['kind']
export type MemberCreateForm = components['schemas']['MemberCreateFormResponse']
export type MemberEditForm = components['schemas']['MemberEditFormResponse']
export type MemberLeaveForm = components['schemas']['MemberLeaveFormResponse']
export type MemberRejoinForm = components['schemas']['MemberRejoinFormResponse']
export type MemberInput = components['schemas']['MemberInput']
export type MemberLeaveRequest = components['schemas']['MemberLeaveRequest']
export type MemberRejoinRequest = components['schemas']['MemberRejoinRequest']
export type MemberAnonymizeRequest = components['schemas']['MemberAnonymizeRequest']
export type MemberImportPreview = components['schemas']['MemberImportPreviewResponse']
export type MemberImportCommit = components['schemas']['MemberImportCommitResponse']
export type MemberFeeTypeOption = components['schemas']['MemberFeeTypeOptionResponse']

// Capital social (cooperativas).
export type CapitalOverview = components['schemas']['CapitalOverviewResponse']
export type CapitalMemberBalance = components['schemas']['CapitalMemberBalanceResponse']
export type MemberCapital = components['schemas']['MemberCapitalResponse']
export type CapitalEntry = components['schemas']['CapitalEntryResponse']
export type CapitalEntryInput = components['schemas']['CapitalEntryRequest']

export type LeaveReason = NonNullable<components['schemas']['LeaveReason']>

export const LEAVE_REASONS: LeaveReason[] = [
  'Voluntary',
  'UnpaidFees',
  'StatuteBreach',
  'Deceased',
  'Other',
]

// Los mismos filtros que Pages/Members/Index.
export type MemberListStatus = 'active' | 'left' | 'all' | 'never' | 'noemail'

export const MEMBER_LIST_STATUSES: MemberListStatus[] = [
  'active',
  'left',
  'all',
  'never',
  'noemail',
]

export const MEMBER_LIST_PAGE_SIZE = 50
