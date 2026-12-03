using System.Collections.Generic;

namespace Assets.Scripts.Operations
{
    public static class OperationInvoker
    {
        private static readonly Stack<(Operation Operation, string Label)> availableUndos = new Stack<(Operation, string)>();
        private static readonly Stack<(Operation Operation, string Label)> availableRedos = new Stack<(Operation, string)>();

        internal static string UndoLabel => availableUndos.TryPeek(out var next) ? next.Label : null;
        internal static string RedoLabel => availableRedos.TryPeek(out var next) ? next.Label : null;

        public static MutableOperation DoOperation(Operation operation) => DoOperation(operation, "编辑蓝图");

        internal static MutableOperation DoOperation(Operation operation, string label)
        {
            TryCloseOperationRecordOnStack();
            operation.Execute();
            PushApplied(operation, label);
            return operation as MutableOperation;
        }

        internal static void RecordAppliedOperation(Operation operation, string label)
        {
            TryCloseOperationRecordOnStack();
            PushApplied(operation, label);
        }

        private static void PushApplied(Operation operation, string label)
        {
            availableRedos.Clear();
            availableUndos.Push((operation, label));
        }

        public static void ConfirmRecordOperation()
        {
            TryCloseOperationRecordOnStack();
        }

        public static void CancelRecordOperation()
        {
            if (availableUndos.TryPeek(out var entry) && entry.Operation is MutableOperation operation && !operation.IsFinished())
            {
                operation.Undo();
                availableUndos.Pop();
            }
        }

        public static void UndoOperation()
        {
            if (!availableUndos.TryPeek(out var entry))
                return;
            TryCloseOperationRecordOnStack();
            entry.Operation.Undo();
            availableUndos.Pop();
            availableRedos.Push(entry);
        }
        public static void RedoOperation()
        {
            if (!availableRedos.TryPeek(out var entry))
                return;
            entry.Operation.Execute();
            availableRedos.Pop();
            availableUndos.Push(entry);
        }
        public static void ClearOperations()
        {
            availableRedos.Clear();
            availableUndos.Clear();
        }

        private static void TryCloseOperationRecordOnStack()
        {
            if (availableUndos.TryPeek(out var entry) && entry.Operation is MutableOperation mutable && !mutable.IsFinished())
                mutable.FinishOperation();
        }
    }
}
