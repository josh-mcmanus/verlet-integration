using System;
using System.Linq;
using Godot;

public partial class Verlet : Node2D
{
	// Rope
	private int   _numRopeSegments   = 100;
	private float _ropeSegmentLength = 10.0f;
	private float _ropeDamping	     = 0.99f;		// 1.0 = less, 0.0 = more
	private float _ropeWidth         = 5.0f;
	private uint  _collisionMask	 = 1;
	private Color _ropeColor         = Colors.Yellow;
	
	private RopeSegment[] _ropeSegments;
	private Vector2 _ropeTargetPosition;
	private Line2D rope;
	
	
	// Physics
	private Vector2 _acceleration = new(0, 10000); // Gravity
	private int     _numConstraintIterations = 8;
	private float 	_collisionRadius = 5.0f;
	private int 	_numSubSteps = 4;				// Number of times per delta, that the physics calculation runs. delta / _numSubSteps
	
	
	// Collision Query
	private PhysicsShapeQueryParameters2D _query;
	private Transform2D _queryTransform;
	private Shape2D _queryShape;
	private float 	_collisionPadding = 20f;
	
	
	// Bounding Box
	private CachedCollider[] _colliderCache = new CachedCollider[64];
	private RectangleShape2D _ropeBoundsShape;
	private Rect2 _ropeBoundsRect;
	private int   _colliderCacheCount = 0;
	private bool  _drawBoundingBox = true;
	
	
	
	public override void _Ready()
	{
        rope = new Line2D
        {
            Width = _ropeWidth,
			DefaultColor = _ropeColor,
			BeginCapMode = Line2D.LineCapMode.Round,
			EndCapMode = Line2D.LineCapMode.Round,
			JointMode = Line2D.LineJointMode.Round,
			Antialiased = true,
        };
		
		
		_queryShape = new CircleShape2D
		{
			Radius = _collisionRadius,
		};
		
		_query = new PhysicsShapeQueryParameters2D
		{
			CollideWithAreas = true,
			CollideWithBodies = true,
			CollisionMask = _collisionMask,
			Shape = _queryShape,
		};
		
		
		_ropeSegments = new RopeSegment[_numRopeSegments];
		
		
		// Populate the rope with segments, starting at the mouse position
		Vector2 startingPosition = GetGlobalMousePosition();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			_ropeSegments[i] = new RopeSegment(startingPosition);
			startingPosition.Y += _ropeSegmentLength;
		}
		
		
		AddChild(rope);
    }
	
	
	public override void _PhysicsProcess(double delta)
	{
		if (_drawBoundingBox)
		{
			QueueRedraw();
		}
		
		// Collision
		// Returns a list of all collision objects within the ropes bounding box (minimum area that fully surrounds the rope)
		var stateSpace = GetWorld2D().DirectSpaceState;
		_colliderCacheCount = 0;
		
		Vector2 min = _ropeSegments[0].CurrentPosition;
		Vector2 max = _ropeSegments[0].CurrentPosition;
		
		foreach (RopeSegment segment in _ropeSegments)
		{
			if (segment.CurrentPosition.X < min.X) min.X = segment.CurrentPosition.X;
			if (segment.CurrentPosition.X > max.X) max.X = segment.CurrentPosition.X;
			
			if (segment.CurrentPosition.Y < min.Y) min.Y = segment.CurrentPosition.Y;
			if (segment.CurrentPosition.Y > max.Y) max.Y = segment.CurrentPosition.Y;
		}
		
		// Add padding, so nearby objects are caught
		float padding = _ropeWidth + _collisionPadding;
		min -= new Vector2(padding, padding);
		max += new Vector2(padding, padding);
		
		
		_ropeBoundsRect  = new Rect2() { Size = max - min, Position = min};
		_ropeBoundsShape = new RectangleShape2D() { Size = _ropeBoundsRect.Size };
		_queryTransform  = new Transform2D(0, _ropeBoundsRect.GetCenter());
		
		
		_query.Shape = _ropeBoundsShape;
		_query.Transform = _queryTransform;
		
		var results = stateSpace.IntersectShape(_query);
		
		
		// Cache collision data
		foreach (var hit in results)
		{
			// Prevent out of bounds exception if there are more collision objects than the array can hold
			if (_colliderCacheCount >= _colliderCache.Length) break;
			
			var colliderObj = hit["collider"].As<CollisionObject2D>();
			int  shapeIndex = hit["shape"].AsInt32();
			uint shapeOwner = colliderObj.ShapeFindOwner(shapeIndex);
			
			// Global transform of object with its parents transform applied (if parent is at (100, 200) then the child is also affected by that)
			Transform2D globalXform = colliderObj.GlobalTransform * colliderObj.ShapeOwnerGetTransform(shapeOwner);
			Shape2D shape = colliderObj.ShapeOwnerGetShape(shapeOwner, shapeIndex);
			
			
			_colliderCache[_colliderCacheCount] = new CachedCollider();
			
			// Cache collision shapes
			if (shape is CircleShape2D circle)
			{
                _colliderCache[_colliderCacheCount] = new CachedCollider
                {
                    Type = ColliderType.Circle,
					Transform = globalXform,
                    Radius = circle.Radius * globalXform.Scale.X
                };
				
				_colliderCacheCount++;
            }
			else if (shape is RectangleShape2D rect)
			{
				_colliderCache[_colliderCacheCount] = new CachedCollider
				{
					Type = ColliderType.Box,
					Transform = globalXform,
					InverseTransform = globalXform.AffineInverse(), // Transform without rotation
					HalfExtents = rect.Size * 0.5f
				};
				
				_colliderCacheCount++;
			}
		}
		
		
		// Run physics
		_ropeTargetPosition = GetGlobalMousePosition();
		
		double subDelta = delta / _numSubSteps;
		for (int x = 0; x < _numSubSteps; x++)
		{
			SimulateRope(subDelta);
			
			for (int y = 0; y < _numConstraintIterations; y++)
			{
				Constraints();
				SimulateCollision();
			}
		}
		
		DrawRope();
	}
	
	
	// Draw bounding box around rope
    public override void _Draw()
    {
		if (_drawBoundingBox)
		{
			DrawRect(_ropeBoundsRect, color:Colors.Red, filled:false, width:1.0f);
		}
    }
	
	
	
	
	private void DrawRope()
	{
		rope.ClearPoints();
		
		for (int i = 0; i < _numRopeSegments; i++)
		{
			RopeSegment segment = _ropeSegments[i];
			rope.AddPoint(segment.CurrentPosition);
		}
	}
	
	
	
	private void SimulateRope(double delta)
	{
		for (int i = 0; i < _numRopeSegments; i++)
		{
			// Skip root segment
			if (i == 0)
			{
				continue;
			}
			
			ref RopeSegment segment = ref _ropeSegments[i];
			
			Vector2 velocity = (segment.CurrentPosition - segment.PreviousPosition) * _ropeDamping;
			Vector2 newPosition = segment.CurrentPosition + velocity + _acceleration * (float)(delta * delta);
			
			segment.PreviousPosition = segment.CurrentPosition;
			segment.CurrentPosition  = newPosition;
		}
		
	}
	
	
	private void SimulateCollision()
	{
		for (int x = 0; x < _ropeSegments.Length; x++)
		{
			ref RopeSegment segment = ref _ropeSegments[x];
			
			for (int y = 0; y < _colliderCacheCount; y++)
			{
				CachedCollider collider = _colliderCache[y];
				
				if (collider.Type == ColliderType.Circle)
				{
					Vector2 diff = segment.CurrentPosition - collider.Transform.Origin;
					float minDist = collider.Radius + _ropeWidth;
					float distSqr = diff.LengthSquared();

					if (distSqr < (minDist * minDist) && distSqr > 0.00001f)
					{
						float dist = Mathf.Sqrt(distSqr);
						Vector2 normal = diff / dist;
						segment.CurrentPosition = collider.Transform.Origin + normal * minDist;
					}
				}
				else if (collider.Type == ColliderType.Box)
				{
					// Convert segment position to be relative to box
					Vector2 localPos = collider.InverseTransform * segment.CurrentPosition;
					Vector2 bounds = collider.HalfExtents + new Vector2(_ropeWidth, _ropeWidth);
					
					float overlapX = bounds.X - Mathf.Abs(localPos.X);
					float overlapY = bounds.Y - Mathf.Abs(localPos.Y);
					
					// Inside box, push along the shallowest axis
					if (overlapX > 0 && overlapY > 0)
					{
						if (overlapX < overlapY)
						{
							float signX = localPos.X >= 0 ? 1f : -1f;
							localPos.X += overlapX * signX;
						}
						else
						{
							float signY = localPos.Y >= 0 ? 1f : -1f;
							localPos.Y += overlapY * signY;
						}
						
						// Transform back to original world space
						segment.CurrentPosition = collider.Transform * localPos;
					}
				}
				
			}
		}
	}
	
	
	
	// Checks if every segment is the correct length
	private void Constraints()
	{
		_ropeSegments[0].CurrentPosition = _ropeTargetPosition;


		// Solve from root to bottom
		for (int i = 0; i < _numRopeSegments; i++)
		{
			SolveDistanceConstraint(i);
		}

		for (int i = _numRopeSegments - 1; i >= 1; i--)
		{
			SolveDistanceConstraint(i);
		}
		
		_ropeSegments[0].CurrentPosition = _ropeTargetPosition;
		
		// for (int i = 1; i < _numRopeSegments; i++)
		// {
		// 	ref RopeSegment currentSegment  = ref _ropeSegments[i];
		// 	ref RopeSegment previousSegment = ref _ropeSegments[i - 1];
			
		// 	float distance = currentSegment.CurrentPosition.DistanceTo(previousSegment.CurrentPosition);
			
		// 	// Segment length is valid
		// 	if (distance <= _ropeSegmentLength)
		// 	{
		// 		continue;
		// 	}
			
		// 	// Vector pointing from first segment to the second
		// 	Vector2 direction = (currentSegment.CurrentPosition - previousSegment.CurrentPosition).Normalized();
			
		// 	float difference = distance - _ropeSegmentLength;
		// 	Vector2 correction = difference * direction;
			
		// 	// Dont effect the first segment, attached to mouse / player / whatever, shouldnt move
		// 	if (i == 1)
		// 	{
		// 		currentSegment.CurrentPosition -= correction;
		// 	}
		// 	else
		// 	{
		// 		// Move both segments toward the correction by half
		// 		currentSegment.CurrentPosition  -= correction * 0.5f;
		// 		previousSegment.CurrentPosition += correction * 0.5f;
		// 	}
		// }
	}
	
	private void SolveDistanceConstraint(int i)
	{
		if (i < 1)
		{
			return;
		}
		if (i > _numRopeSegments)
		{
			return;
		}
		
		ref RopeSegment currentSegment  = ref _ropeSegments[i];
		ref RopeSegment previousSegment = ref _ropeSegments[i - 1];
		
		Vector2 difference = currentSegment.CurrentPosition - previousSegment.CurrentPosition;
		float distance = difference.Length();

		if (distance <= _ropeSegmentLength || distance == 0)
		{
			return;
		}
		
		Vector2 direction = difference / distance;
		
		float error = distance - _ropeSegmentLength;
		Vector2 correction = error * direction;

		if (i == 1)
		{
			currentSegment.CurrentPosition -= correction;
		}
		else
		{
			currentSegment.CurrentPosition  -= correction * 0.5f;
			previousSegment.CurrentPosition += correction * 0.5f;
		}
	}
	
	
	
	public struct RopeSegment(Vector2 position)
	{
		public Vector2 CurrentPosition  = position;
		public Vector2 PreviousPosition = position;
	}
	
	
	public struct CachedCollider()
	{
		public ColliderType Type;
		
		// Basically all the required movements to transform the object from (0,0) to its current position
		public Transform2D  Transform;
		
		// Instead of rotating everything to match the boxes rotation for comparisons, this rotates the box back to 0
		// Multiplying any point by this gives that points position relative to the box, as if the box was at position (0,0) with 0 rotation
		// E.g. box = (500, 300) rope = (500, 310) so it would return (0, 10) because from that perspective the rope is only 10 away
		// Then just multiply by the regular transform to get it back to normal after applying collision movements
		public Transform2D  InverseTransform; 
		
		// Half because when comparing if a point is collided, because as above, it is relative to 0,0
		// Just compare the absolute position, if it is less than the half extents it is inside
		// E.g. box = (50, 40) point = (-20, 30) the point is inside because the box goes 50 left to right, and 40 up and down
		// so the absolute is (20, 30) which is less than the box numbers, so it is inside, which is way easier / faster / cheaper to calculate
		public Vector2      HalfExtents;
		
		// Because the circle rotated is the same, it doesnt need the inverse transform
		public float        Radius;
	}
	
	public enum ColliderType
	{
		Circle,
		Box
	}
	
}
