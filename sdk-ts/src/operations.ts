import { z } from "zod";
import type { ApiError } from "./errors.ts";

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
  readonly responseSchema: z.core.$ZodType<TRes, unknown>;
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

/**
 * Narrows an entity's full field map based on a literal `select` tuple.
 * - Omitted, `null`, or `[]` returns all `TFields` (matching server behavior).
 * - A wide `keyof TFields` array returns `Partial<TFields>`.
 * - A literal tuple `["id", "number"]` returns `{ id: ...; number: ... }`.
 */
export type SelectedFields<
  TFields,
  TSelect extends readonly (keyof TFields)[] | null | undefined,
> = [TSelect] extends [null | undefined]
  ? TFields
  : TSelect extends readonly (infer K extends keyof TFields)[]
    ? [K] extends [never]
      ? TFields
      : keyof TFields extends K
        ? Partial<TFields>
        : { [P in K]: TFields[P] }
    : TFields;

/**
 * Rebuilds the query literal shape from the `select`/`include` type arguments of a
 * query operation, so `{Entity}Selected` can still narrow the response.
 *
 * Query operations accept `Query & { select?: TSelect; include?: TInclude }` rather
 * than a single inferred `TQuery`. Excess property checking is skipped for object
 * literals checked against a type-parameter constraint, so keeping the rest of the
 * parameter concrete is what makes a mistyped member (for example `filter` instead of
 * `filters`) a compile error.
 */
export type QueryShape<TSelect, TInclude = undefined> =
  ([TSelect] extends [undefined]
    ? { readonly select?: never }
    : [undefined] extends [TSelect]
      ? { readonly select?: TSelect & ({} | null) }
      : { readonly select: TSelect & ({} | null) }) &
  ([TInclude] extends [undefined]
    ? { readonly include?: never }
    : [undefined] extends [TInclude]
      ? { readonly include?: TInclude & ({} | null) }
      : { readonly include: TInclude & ({} | null) });

export type FieldSchemas<TFields> = {
  readonly [K in keyof TFields]: z.core.$ZodType<TFields[K], unknown>;
};

export function buildProjectionSchema<TResult>(
  fields: Readonly<Record<string, z.core.SomeType>>,
  query?: {
    readonly select?: readonly string[] | null | undefined;
    readonly include?: Readonly<Record<string, unknown>> | null | undefined;
  },
  includes?: Readonly<Record<string, (subQuery: any) => z.core.SomeType>>,
): z.ZodType<TResult, unknown>;
export function buildProjectionSchema(
  fields: Readonly<Record<string, z.core.SomeType>>,
  query?: {
    readonly select?: readonly string[] | null | undefined;
    readonly include?: Readonly<Record<string, unknown>> | null | undefined;
  },
  includes?: Readonly<Record<string, (subQuery: any) => z.core.SomeType>>,
): z.ZodType<unknown, unknown> {
  const shape: Record<string, z.core.SomeType> = {};
  const select = query?.select;

  if (!select || select.length === 0) {
    for (const [key, schema] of Object.entries(fields)) {
      shape[key] = schema;
    }
  } else {
    for (const key of select) {
      const schema = fields[key];
      if (schema !== undefined) {
        shape[key] = schema;
      }
    }
  }

  if (query?.include && includes) {
    for (const [key, subQuery] of Object.entries(query.include)) {
      if (subQuery !== undefined && subQuery !== null) {
        const buildInclude = includes[key];
        if (buildInclude) {
          shape[key] = buildInclude(subQuery);
        }
      }
    }
  }

  return z.object(shape);
}
