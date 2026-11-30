namespace FlexTFTP;

internal readonly record struct TransferRequest(string File, string Path, string Host, int Port);
