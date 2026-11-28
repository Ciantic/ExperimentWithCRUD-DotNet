import {
  type ApiError,
  BadRequestError,
  BatchRollbackError,
  ConflictError,
  ForbiddenError,
  NotFoundError,
  UnauthorizedError,
  UnexpectedApiError,
} from "./errors.ts";
import {
  type BatchEntry,
  type BatchEntryResult,
  BatchEntryResultSchema,
  type ProblemDetails,
  type ValidationProblemDetails,
} from "./generated/types.ts";
import type {
  AnyOperation,
  BatchChild,
  BatchOperation,
  ErrorMatcher,
  HttpOperation,
  TransactionOperation,
} from "./operations.ts";

export type ApiClientOptions = {
  readonly baseUrl: string;
  readonly fetch?: typeof globalThis.fetch;
  readonly headers?: HeadersInit;
  readonly credentials?: RequestCredentials;
};

export type ExecResult<TOp> =
  TOp extends HttpOperation<infer TRes, any>
    ? TRes
    : TOp extends TransactionOperation<infer TOps>
      ? {
          readonly committed: true;
          readonly results: { -readonly [K in keyof TOps]: ExecResult<TOps[K]> };
        }
      : TOp extends BatchOperation<infer TOps>
        ? { -readonly [K in keyof TOps]: ExecResult<TOps[K]> }
        : never;

export type SafeHttpResult<TRes, TErr extends ApiError> =
  | { readonly ok: true; readonly status: number; readonly data: TRes }
  | { readonly ok: false; readonly status: number; readonly error: TErr | UnexpectedApiError };

export type SafeResult<TOp> =
  TOp extends HttpOperation<infer TRes, infer TErr>
    ? SafeHttpResult<TRes, TErr>
    : TOp extends TransactionOperation<infer TOps>
      ? {
          readonly committed: boolean;
          readonly results: { -readonly [K in keyof TOps]: SafeResult<TOps[K]> };
        }
      : TOp extends BatchOperation<infer TOps>
        ? { -readonly [K in keyof TOps]: SafeResult<TOps[K]> }
        : never;

export class ApiClient {
  private readonly baseUrl: string;
  private readonly fetchImpl: typeof globalThis.fetch;
  private readonly defaultHeaders: HeadersInit | undefined;
  private readonly credentials: RequestCredentials | undefined;

  constructor(options: ApiClientOptions) {
    this.baseUrl = options.baseUrl.replace(/\/+$/, "");
    this.fetchImpl = options.fetch ?? globalThis.fetch.bind(globalThis);
    this.defaultHeaders = options.headers;
    this.credentials = options.credentials;
  }

  async exec<TOp extends AnyOperation>(operation: TOp): Promise<ExecResult<TOp>> {
    if (operation.kind === "request") {
      const result = await this.executeHttp(operation);
      if (!result.ok) {
        throw result.error;
      }

      return result.data as ExecResult<TOp>;
    }

    if (operation.kind === "transaction") {
      const entries = [toBatchEntry(operation)];
      const rawResults = await this.sendBatch(entries);
      const txResult = rawResults[0];
      if (!txResult) {
        throw new UnexpectedApiError(500, null, "empty_batch_response");
      }

      const safeTx = mapBatchResult(operation, txResult);
      if (!("committed" in safeTx)) {
        throw new UnexpectedApiError(500, txResult, "invalid_transaction_result");
      }

      return unwrapTransaction(safeTx) as ExecResult<TOp>;
    }

    const entries = operation.operations.map(toBatchEntry);
    const rawResults = await this.sendBatch(entries);
    const safeResults = operation.operations.map((op, index) => {
      const raw = rawResults[index];
      if (!raw) {
        throw new UnexpectedApiError(500, null, "missing_batch_result");
      }

      return mapBatchResult(op, raw);
    });

    return safeResults.map((item) => {
      if ("committed" in item) {
        return unwrapTransaction(item);
      }

      if (!item.ok) {
        throw item.error;
      }

      return item.data;
    }) as ExecResult<TOp>;
  }

  async safeExec<TOp extends AnyOperation>(operation: TOp): Promise<SafeResult<TOp>> {
    if (operation.kind === "request") {
      return (await this.executeHttp(operation)) as SafeResult<TOp>;
    }

    if (operation.kind === "transaction") {
      const entries = [toBatchEntry(operation)];
      const rawResults = await this.sendBatch(entries);
      const txResult = rawResults[0];
      if (!txResult) {
        throw new UnexpectedApiError(500, null, "empty_batch_response");
      }

      return mapBatchResult(operation, txResult) as SafeResult<TOp>;
    }

    const entries = operation.operations.map(toBatchEntry);
    const rawResults = await this.sendBatch(entries);

    return operation.operations.map((op, index) => {
      const raw = rawResults[index];
      if (!raw) {
        throw new UnexpectedApiError(500, null, "missing_batch_result");
      }

      return mapBatchResult(op, raw);
    }) as SafeResult<TOp>;
  }

  private async executeHttp<TRes, TErr extends ApiError>(
    operation: HttpOperation<TRes, TErr>,
  ): Promise<SafeHttpResult<TRes, TErr>> {
    const response = await this.fetchImpl(this.buildUrl(operation.path), {
      method: operation.method,
      headers: this.buildHeaders(operation.body !== undefined),
      ...(operation.body !== undefined ? { body: JSON.stringify(operation.body) } : {}),
      ...(this.credentials !== undefined ? { credentials: this.credentials } : {}),
    });

    const body = await readJsonOrUndefined(response);

    if (response.ok) {
      const data = operation.responseSchema.parse(body);
      return { ok: true, status: response.status, data };
    }

    return {
      ok: false,
      status: response.status,
      error: resolveError(response.status, body, operation.errors),
    };
  }

  private async sendBatch(entries: BatchEntry[]): Promise<BatchEntryResult[]> {
    const response = await this.fetchImpl(this.buildUrl("/api/batch"), {
      method: "POST",
      headers: this.buildHeaders(true),
      body: JSON.stringify(entries),
      ...(this.credentials !== undefined ? { credentials: this.credentials } : {}),
    });

    const body = await readJsonOrUndefined(response);

    if (!response.ok) {
      throw resolveError(response.status, body, []);
    }

    return BatchEntryResultSchema.array().parse(body);
  }

  private buildUrl(path: string): string {
    const normalizedPath = path.startsWith("/") ? path : `/${path}`;
    return `${this.baseUrl}${normalizedPath}`;
  }

  private buildHeaders(hasBody: boolean): Headers {
    const headers = new Headers(this.defaultHeaders);
    if (hasBody && !headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }

    return headers;
  }
}

function toBatchEntry(op: BatchChild): BatchEntry {
  if (op.kind === "request") {
    return {
      kind: "request",
      method: op.method,
      path: op.path,
      ...(op.id !== undefined ? { id: op.id } : {}),
      ...(op.body !== undefined ? { body: op.body } : {}),
      abortParentOnFailure: false,
      isTransaction: false,
    };
  }

  return {
    kind: "transaction",
    operations: op.operations.map(toBatchEntry),
    ...(op.id !== undefined ? { id: op.id } : {}),
    abortParentOnFailure: op.abortParentOnFailure ?? false,
    isTransaction: true,
  };
}

function mapBatchResult(op: BatchChild, raw: BatchEntryResult): SafeResult<BatchChild> {
  if (op.kind === "request") {
    const status = raw.status ?? 500;
    const body = raw.body ?? undefined;

    if (status >= 200 && status < 300) {
      return {
        ok: true,
        status,
        data: op.responseSchema.parse(body),
      };
    }

    return {
      ok: false,
      status,
      error: resolveError(status, body, op.errors),
    };
  }

  const rawChildren = raw.results ?? [];
  const mappedChildren = op.operations.map((child, index) => {
    const childRaw = rawChildren[index];
    if (!childRaw) {
      throw new UnexpectedApiError(500, null, "missing_batch_result");
    }

    return mapBatchResult(child, childRaw);
  });

  return {
    committed: raw.committed ?? false,
    results: mappedChildren,
  };
}

function unwrapTransaction(
  tx: { readonly committed: boolean; readonly results: readonly SafeResult<BatchChild>[] },
): { readonly committed: true; readonly results: unknown[] } {
  const unwrapped = tx.results.map((item) => {
    if ("committed" in item) {
      return unwrapTransaction(item);
    }

    if (!item.ok) {
      throw item.error;
    }

    return item.data;
  });

  if (!tx.committed) {
    throw new BatchRollbackError(tx.results);
  }

  return { committed: true, results: unwrapped };
}

function resolveError<TErr extends ApiError>(
  status: number,
  body: unknown,
  matchers: readonly ErrorMatcher<TErr>[],
): TErr | UnexpectedApiError {
  const code = extractErrorCode(body);

  if (code !== undefined) {
    const byCode = matchers.find((m) => m.status === status && m.code === code);
    if (byCode) {
      return byCode.parse(body);
    }
  }

  const byStatus = matchers.find((m) => m.status === status && m.code === undefined);
  if (byStatus) {
    return byStatus.parse(body);
  }

  switch (status) {
    case 400:
      return new BadRequestError(body as ProblemDetails | ValidationProblemDetails) as unknown as UnexpectedApiError;
    case 401:
      return new UnauthorizedError(body as ProblemDetails | undefined) as unknown as UnexpectedApiError;
    case 403:
      return new ForbiddenError(body as ProblemDetails | undefined) as unknown as UnexpectedApiError;
    case 404:
      return new NotFoundError(body as ProblemDetails) as unknown as UnexpectedApiError;
    case 409:
      return new ConflictError(body as ProblemDetails) as unknown as UnexpectedApiError;
    default:
      return new UnexpectedApiError(status, body, code);
  }
}

function extractErrorCode(body: unknown): string | undefined {
  if (typeof body !== "object" || body === null) {
    return undefined;
  }

  const record = body as Record<string, unknown>;
  if (typeof record["code"] === "string" && record["code"].length > 0) {
    return record["code"];
  }

  if (typeof record["type"] === "string" && record["type"].length > 0) {
    return record["type"];
  }

  return undefined;
}

async function readJsonOrUndefined(response: Response): Promise<unknown> {
  if (response.status === 204 || response.status === 205) {
    return undefined;
  }

  const text = await response.text();
  if (text.trim().length === 0) {
    return undefined;
  }

  const contentType = response.headers.get("content-type") ?? "";
  if (contentType.includes("json")) {
    return JSON.parse(text) as unknown;
  }

  return text;
}
