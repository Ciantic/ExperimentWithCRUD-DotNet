import type { ProblemDetails, ValidationProblemDetails } from "./generated/types.ts";

/**
 * Base class for all typed HTTP / domain errors returned by the API.
 */
export abstract class ApiError<
  TStatus extends number = number,
  TBody = unknown,
> extends Error {
  abstract readonly status: TStatus;
  abstract readonly code: string;
  readonly body: TBody;

  constructor(body: TBody, message?: string) {
    super(message ?? extractErrorMessage(body) ?? "API request failed.");
    this.name = new.target.name;
    this.body = body;
  }
}

export class BadRequestError<
  TBody = ProblemDetails | ValidationProblemDetails,
> extends ApiError<400, TBody> {
  readonly status = 400 as const;
  readonly code = "bad_request" as const;
}

export class UnauthorizedError<TBody = ProblemDetails | undefined> extends ApiError<
  401,
  TBody
> {
  readonly status = 401 as const;
  readonly code = "unauthorized" as const;
}

export class ForbiddenError<TBody = ProblemDetails | undefined> extends ApiError<
  403,
  TBody
> {
  readonly status = 403 as const;
  readonly code = "forbidden" as const;
}

export class NotFoundError<TBody = ProblemDetails> extends ApiError<404, TBody> {
  readonly status = 404 as const;
  readonly code = "not_found" as const;
}

export class ConflictError<TBody = ProblemDetails> extends ApiError<409, TBody> {
  readonly status = 409 as const;
  readonly code = "conflict" as const;
}

/**
 * Fallback error thrown when the server returns an HTTP status or payload
 * that does not match any declared endpoint error.
 */
export class UnexpectedApiError extends ApiError<number, unknown> {
  readonly status: number;
  readonly code: string;

  constructor(status: number, body: unknown, code = "unexpected_error", message?: string) {
    super(body, message ?? `Unexpected API error (HTTP ${status}).`);
    this.status = status;
    this.code = code;
  }
}

/**
 * Thrown by `client.exec(...)` when a transaction in a batch rolled back
 * without a more specific inner operation error.
 */
export class BatchRollbackError extends Error {
  readonly results: readonly unknown[];

  constructor(results: readonly unknown[], message = "Batch transaction rolled back.") {
    super(message);
    this.name = new.target.name;
    this.results = results;
  }
}

function extractErrorMessage(body: unknown): string | undefined {
  if (typeof body !== "object" || body === null) {
    return undefined;
  }

  const record = body as Record<string, unknown>;
  if (typeof record["title"] === "string" && record["title"].length > 0) {
    return typeof record["detail"] === "string" && record["detail"].length > 0
      ? `${record["title"]}: ${record["detail"]}`
      : record["title"];
  }

  if (typeof record["message"] === "string" && record["message"].length > 0) {
    return record["message"];
  }

  return undefined;
}
