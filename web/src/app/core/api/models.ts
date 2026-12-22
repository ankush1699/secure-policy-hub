import { components } from './schema';

type Schemas = components['schemas'];

export type Session = Schemas['SessionResponse'];
export type MfaChallenge = Schemas['MfaChallengeResponse'];
export type MfaSetup = Schemas['MfaSetup'];
export type RecoveryCodes = Schemas['RecoveryCodesResponse'];
export type User = Schemas['UserResponse'];
export type UserPage = Schemas['PagedResponseOfUserResponse'];
export type Policy = Schemas['PolicyResponse'];
export type PolicyPage = Schemas['PagedResponseOfPolicyResponse'];
export type PolicyStatus = Schemas['PolicyStatus'];
export type PolicySort = Schemas['PolicySort'];
export type PolicyType = Schemas['PolicyType'];
export type Customer = Schemas['CustomerResponse'];
export type CustomerAssignment = Schemas['CustomerAssignmentResponse'];
export type CustomerAssignmentPage = Schemas['PagedResponseOfCustomerAssignmentResponse'];
export type Claim = Schemas['ClaimResponse'];
export type ClaimPage = Schemas['PagedResponseOfClaimResponse'];
export type ClaimStatus = Schemas['ClaimStatus'];
export type ClaimAction = Schemas['ClaimAction'];
export type ClaimDocument = Schemas['ClaimDocumentResponse'];
export type AuditEntry = Schemas['AuditEntry'];
export type AuditPage = Schemas['PagedResponseOfAuditEntry'];
export type AuditOutcome = Schemas['AuditOutcome'];
export type ClaimsSummaryRow = Schemas['ClaimsSummaryRow'];
export type RegisterRequest = Schemas['RegisterRequest'];

export type Role = 'Customer' | 'Agent' | 'Adjuster' | 'Admin';
export const ROLES: readonly Role[] = ['Customer', 'Agent', 'Adjuster', 'Admin'];

export const POLICY_STATUSES: readonly PolicyStatus[] = ['Draft', 'Quoted', 'Active', 'Cancelled', 'Expired'];
export const CLAIM_STATUSES: readonly ClaimStatus[] = ['Submitted', 'UnderReview', 'Approved', 'Rejected', 'Paid'];
export const POLICY_TYPES: readonly PolicyType[] = ['Home', 'Auto', 'Travel', 'Liability'];
