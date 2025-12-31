# Network packets

## Server -> Client
* 0 = Server message (string UTF-8)
* 1 = ChunkData
* 2 = PlayerTransformData

## Client -> Server
* 0 = Login username (string UTF-8)
* 1 = ChunkDataRequest
* 2 = PlayerTransformData