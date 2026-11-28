import type { z } from "zod";
import type { ApiError } from "./errors.js";

export type HttpMethod = "GET" | "POST" | "PATCH" | "PUT" | "DELETE";

/**
 * Describes how an HTTP error status (and optional domain error `code`)
 * maps to a typed `ApiError` subclass.
 */
export type ErrorMatcher<TErr extends ApiError = ApiError> = {
  readonly status: number;
  readonly code?: string;
  readonly parse: (body: unknown) => TErr;
};

/**
 * Pure descriptor of a single HTTP controller call.
 */
export type HttpOperation<TRes, TErr extends ApiError = never> = {
  readonly kind: "request";
  readonly operationId: string;
  readonly method: HttpMethod;
  readonly path: string;
  readonly id?: string;
  readonly body?: unknown;
  readonly responseSchema: z.ZodType<TRes>;
  readonly errors: readonly ErrorMatcher<TErr>[];
};

export type BatchChild =
  | HttpOperation<any, any>
  | TransactionOperation<readonly BatchChild[]>;

export type TransactionOptions = {
  readonly id?: string;
  readonly abortParentOnFailure?: boolean;
};

/**
 * Pure descriptor of a transactional block executed via `POST /api/batch`.
 */
export type TransactionOperation<TOps extends readonly BatchChild[]> = {
  readonly kind: "transaction";
  readonly id?: string;
  readonly abortParentOnFailure?: boolean;
  readonly operations: TOps;
};

/**
 * Pure descriptor of a batch executed via `POST /api/batch`.
 */
export type BatchOperation<TOps extends readonly BatchChild[]> = {
  readonly kind: "batch";
  readonly operations: TOps;
};

export type AnyOperation =
  | HttpOperation<any, any>
  | TransactionOperation<readonly BatchChild[]>
  | BatchOperation<readonly BatchChild[]>;

/**
 * Groups multiple operations (requests and/or nested transactions) into a single
 * `POST /api/batch` call.
 */
export function batch<const TOps extends readonly BatchChild[]>(
  operations: TOps,
): BatchOperation<TOps> {
  return { kind: "batch", operations };
}

/**
 * Groups operations into a database transaction (or savepoint when nested)
 * executed via `POST /api/batch`.
 */
export function transaction<const TOps extends readonly BatchChild[]>(
  operations: TOps,
  options?: TransactionOptions,
): TransactionOperation<TOps> {
  return {
    kind: "transaction",
    operations,
    ...(options?.id !== undefined ? { id: options.id } : {}),
    ...(options?.abortParentOnFailure !== undefined
      ? { abortParentOnFailure: options.abortParentOnFailure }
      : {}),
  };
}

/**
 * Encodes a query payload object into a `?q=...` query string suffix.
 * Returns `""` when `query` is omitted.
 */
export function encodeQueryString(query: unknown): string {
  if (query === undefined || query === null) {
    return "";
  }

  return `?q=${encodeURIComponent(JSON.stringify(query))}`;
}
